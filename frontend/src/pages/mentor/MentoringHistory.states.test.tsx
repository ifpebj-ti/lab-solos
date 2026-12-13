import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import MentoringHistory from './MentoringHistory';

const api = vi.hoisted(() => ({
  getUserForMentoring: vi.fn(),
  getLoansByUserId: vi.fn(),
}));

vi.mock('@/integration/Users', () => ({
  getUserForMentoring: api.getUserForMentoring,
}));
vi.mock('@/integration/Loans', () => ({
  getLoansByUserId: api.getLoansByUserId,
}));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const mentorado = {
  id: 81,
  nomeCompleto: 'Mentorado da turma',
  email: 'mentorado@example.invalid',
  telefone: '81966665555',
  dataIngresso: '2026-09-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentorado',
  cidade: 'Belo Jardim',
  curso: 'ES',
  instituicao: 'IFPE',
};

const emprestimo = (id: number, dataRealizacao: string) => ({
  id,
  dataRealizacao,
  dataDevolucao: null,
  dataAprovacao: null,
  status: 'Aprovado',
  produtos: [],
  solicitante: null,
  aprovador: null,
});

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const renderPage = (entry = '/mentor/history/mentoring?id=81') =>
  render(
    <MemoryRouter initialEntries={[entry]}>
      <Link to='/mentor/history/mentoring?id=82'>Outro mentorado</Link>
      <MentoringHistory />
    </MemoryRouter>
  );

const loanIds = () =>
  within(screen.getByRole('list', { name: 'Histórico de mentorados' }))
    .getAllByRole('link')
    .map((link) => link.textContent);

describe('MentoringHistory: carregamento, vazio, erro e seleção', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    api.getUserForMentoring.mockResolvedValue(mentorado);
    api.getLoansByUserId.mockResolvedValue([]);
  });

  it('exibe carregamento com retorno enquanto o mentorado não responde', () => {
    api.getUserForMentoring.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');
    expect(screen.getByRole('link', { name: 'Voltar' })).toHaveAttribute(
      'href',
      '/mentor/my-class'
    );
  });

  it('não consulta a API sem um ID válido na URL', async () => {
    renderPage('/mentor/history/mentoring');

    expect(await screen.findByText('Selecione um registro para consultar')).toBeInTheDocument();
    expect(api.getUserForMentoring).not.toHaveBeenCalled();
  });

  it('recupera o mentorado ao repetir após falha transitória', async () => {
    api.getUserForMentoring
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce(mentorado);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar o usuário');
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Mentorado da turma')).toBeInTheDocument();
    expect(screen.getByText('81966665555')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('informa quando o mentorado ainda não tem empréstimos', async () => {
    renderPage();

    expect(
      await screen.findByText('Este mentorado ainda não possui empréstimos registrados.')
    ).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Paginação' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Desativar Mentorado' })).toHaveAttribute(
      'href',
      '/mentor/my-class'
    );
  });

  it('inverte a ordem e distingue filtro sem resultado de lista vazia', async () => {
    api.getLoansByUserId.mockResolvedValue([
      emprestimo(812, '2026-09-05T10:00:00'),
      emprestimo(811, '2026-09-02T10:00:00'),
    ]);

    renderPage();

    await screen.findByRole('link', { name: '811' });
    expect(loanIds()).toEqual(['811', '812']);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));
    expect(loanIds()).toEqual(['812', '811']);

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: '1999' },
    });
    expect(
      screen.getByText('Nenhum empréstimo encontrado para os filtros aplicados.')
    ).toBeInTheDocument();
    expect(
      screen.queryByText('Este mentorado ainda não possui empréstimos registrados.')
    ).not.toBeInTheDocument();
  });

  it('repete a consulta dos empréstimos mantendo os dados do mentorado', async () => {
    api.getLoansByUserId
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce([emprestimo(811, '2026-09-02T10:00:00')]);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os empréstimos do usuário');
    expect(screen.getByText('Mentorado da turma')).toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByRole('link', { name: '811' })).toHaveAttribute(
      'href',
      '/mentor/history/loan?id=811'
    );
  });

  it('descarta o mentorado anterior quando a URL muda durante a consulta', async () => {
    const firstUser = deferred<unknown>();
    api.getUserForMentoring
      .mockReturnValueOnce(firstUser.promise)
      .mockResolvedValueOnce({ ...mentorado, id: 82, nomeCompleto: 'Mentorado novo' });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro mentorado' }));
    expect(await screen.findByText('Mentorado novo')).toBeInTheDocument();

    await act(async () => {
      firstUser.resolve(mentorado);
    });

    expect(screen.queryByText('Mentorado da turma')).not.toBeInTheDocument();
    expect(api.getLoansByUserId).toHaveBeenCalledTimes(1);
    expect(api.getLoansByUserId).toHaveBeenCalledWith({ id: 82 });
  });

  it('ignora a falha atrasada do mentorado anterior', async () => {
    const firstUser = deferred<unknown>();
    api.getUserForMentoring
      .mockReturnValueOnce(firstUser.promise)
      .mockResolvedValueOnce({ ...mentorado, id: 82, nomeCompleto: 'Mentorado novo' });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro mentorado' }));
    expect(await screen.findByText('Mentorado novo')).toBeInTheDocument();

    await act(async () => {
      firstUser.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('descarta os empréstimos do mentorado anterior quando a URL muda', async () => {
    const firstLoans = deferred<unknown>();
    api.getUserForMentoring
      .mockResolvedValueOnce(mentorado)
      .mockResolvedValueOnce({ ...mentorado, id: 82, nomeCompleto: 'Mentorado novo' });
    api.getLoansByUserId
      .mockReturnValueOnce(firstLoans.promise)
      .mockResolvedValueOnce([emprestimo(821, '2026-09-04T10:00:00')]);

    renderPage();
    expect(await screen.findByText('Mentorado da turma')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('link', { name: 'Outro mentorado' }));
    expect(await screen.findByRole('link', { name: '821' })).toBeInTheDocument();

    await act(async () => {
      firstLoans.resolve([emprestimo(811, '2026-09-02T10:00:00')]);
    });

    expect(loanIds()).toEqual(['821']);
  });

  it('ignora a falha atrasada dos empréstimos do mentorado anterior', async () => {
    const firstLoans = deferred<unknown>();
    api.getUserForMentoring
      .mockResolvedValueOnce(mentorado)
      .mockResolvedValueOnce({ ...mentorado, id: 82, nomeCompleto: 'Mentorado novo' });
    api.getLoansByUserId.mockReturnValueOnce(firstLoans.promise).mockResolvedValueOnce([]);

    renderPage();
    expect(await screen.findByText('Mentorado da turma')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('link', { name: 'Outro mentorado' }));
    expect(
      await screen.findByText('Este mentorado ainda não possui empréstimos registrados.')
    ).toBeInTheDocument();

    await act(async () => {
      firstLoans.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('Mentorado novo')).toBeInTheDocument();
  });
});
