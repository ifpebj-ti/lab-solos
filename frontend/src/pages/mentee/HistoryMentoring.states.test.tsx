import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { establishTestSession } from '@/test/session';

import HistoryMentoring from './HistoryMentoring';

const api = vi.hoisted(() => ({
  getUserById: vi.fn(),
  getLoansByUserId: vi.fn(),
}));

vi.mock('@/integration/Users', () => ({ getUserById: api.getUserById }));
vi.mock('@/integration/Loans', () => ({
  getLoansByUserId: api.getLoansByUserId,
}));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const mentorado = {
  id: 91,
  nomeCompleto: 'Mentorado da sessão',
  email: 'mentee@example.invalid',
  telefone: '81977776666',
  dataIngresso: '2026-09-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentorado',
  tipoUsuario: 'Academico',
  cidade: 'Belo Jardim',
  curso: 'ES',
  instituicao: 'IFPE',
  responsavel: null,
};

const emprestimo = (id: number, dataRealizacao: string) => ({
  id,
  dataRealizacao,
  dataDevolucao: null,
  dataAprovacao: null,
  status: 'Pendente',
  produtos: [],
  solicitante: null,
  aprovador: null,
});

const page = () => (
  <MemoryRouter initialEntries={['/mentee/history/mentoring']}>
    <HistoryMentoring />
  </MemoryRouter>
);

const renderPage = () => render(page());

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const loanIds = () =>
  within(screen.getByRole('list', { name: 'Histórico de mentorados' }))
    .getAllByRole('link')
    .map((link) => link.textContent);

describe('HistoryMentoring: carregamento, vazio, erro e sessão', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    establishTestSession('91', 'Mentorado');
    api.getUserById.mockResolvedValue(mentorado);
    api.getLoansByUserId.mockResolvedValue([]);
  });

  it('exibe carregamento com retorno enquanto a identidade não responde', () => {
    api.getUserById.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');
    expect(screen.getByRole('link', { name: 'Voltar' })).toBeInTheDocument();
  });

  it('não consulta a API sem sessão e pede um registro', async () => {
    window.localStorage.clear();
    window.sessionStorage.clear();

    renderPage();

    expect(await screen.findByText('Selecione um registro para consultar')).toBeInTheDocument();
    expect(api.getUserById).not.toHaveBeenCalled();
    expect(api.getLoansByUserId).not.toHaveBeenCalled();
  });

  it('apresenta falha da identidade com retorno e recupera ao repetir', async () => {
    api.getUserById
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce(mentorado);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar o usuário');
    expect(screen.getByRole('link', { name: 'Voltar' })).toBeInTheDocument();
    expect(api.getLoansByUserId).not.toHaveBeenCalled();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Mentorado da sessão')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('trata identidade fora do contrato como falha', async () => {
    api.getUserById.mockResolvedValue({ ...mentorado, instituicao: null });

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o usuário'
    );
    expect(screen.queryByText('Mentorado da sessão')).not.toBeInTheDocument();
  });

  it('distingue filtro sem resultado da ausência de empréstimos e inverte a ordem', async () => {
    api.getLoansByUserId.mockResolvedValue([
      emprestimo(902, '2026-09-03T10:00:00'),
      emprestimo(901, '2026-09-01T10:00:00'),
    ]);

    renderPage();

    expect(await screen.findByText('Mentorado da sessão')).toBeInTheDocument();
    expect(screen.getByText('81977776666')).toBeInTheDocument();
    expect(loanIds()).toEqual(['901', '902']);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));
    expect(loanIds()).toEqual(['902', '901']);

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: '2026-09-03' },
    });
    expect(loanIds()).toEqual(['902']);

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: '1999' },
    });
    expect(
      screen.getByText('Nenhum empréstimo encontrado para os filtros aplicados.')
    ).toBeInTheDocument();
    expect(screen.queryByText(/ainda não possui empréstimos/i)).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Paginação' })).not.toBeInTheDocument();
  });

  it('repete a consulta dos empréstimos sem perder a identidade', async () => {
    api.getLoansByUserId
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce([emprestimo(901, '2026-09-01T10:00:00')]);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(screen.getByText('Mentorado da sessão')).toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByRole('link', { name: '901' })).toHaveAttribute(
      'href',
      '/mentee/history/loan?id=901'
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('descarta a identidade da sessão anterior quando a sessão muda durante a consulta', async () => {
    const firstUser = deferred<unknown>();
    api.getUserById
      .mockReturnValueOnce(firstUser.promise)
      .mockResolvedValueOnce({ ...mentorado, id: 92, nomeCompleto: 'Nova sessão' });

    const { rerender } = renderPage();
    establishTestSession('92', 'Mentorado');
    rerender(page());
    expect(await screen.findByText('Nova sessão')).toBeInTheDocument();
    expect(api.getUserById).toHaveBeenLastCalledWith({ id: '92' });

    await act(async () => {
      firstUser.resolve(mentorado);
    });

    expect(screen.queryByText('Mentorado da sessão')).not.toBeInTheDocument();
    expect(api.getLoansByUserId).toHaveBeenCalledTimes(1);
    expect(api.getLoansByUserId).toHaveBeenCalledWith({ id: '92' });
  });

  it('ignora a falha atrasada da sessão anterior', async () => {
    const firstUser = deferred<unknown>();
    api.getUserById
      .mockReturnValueOnce(firstUser.promise)
      .mockResolvedValueOnce({ ...mentorado, id: 92, nomeCompleto: 'Nova sessão' });

    const { rerender } = renderPage();
    establishTestSession('92', 'Mentorado');
    rerender(page());
    expect(await screen.findByText('Nova sessão')).toBeInTheDocument();

    await act(async () => {
      firstUser.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('descarta os empréstimos da sessão anterior quando a sessão muda', async () => {
    const firstLoans = deferred<unknown>();
    api.getUserById
      .mockResolvedValueOnce(mentorado)
      .mockResolvedValueOnce({ ...mentorado, id: 92, nomeCompleto: 'Nova sessão' });
    api.getLoansByUserId
      .mockReturnValueOnce(firstLoans.promise)
      .mockResolvedValueOnce([emprestimo(921, '2026-09-04T10:00:00')]);

    const { rerender } = renderPage();
    expect(await screen.findByText('Mentorado da sessão')).toBeInTheDocument();
    establishTestSession('92', 'Mentorado');
    rerender(page());
    expect(await screen.findByRole('link', { name: '921' })).toBeInTheDocument();

    await act(async () => {
      firstLoans.resolve([emprestimo(901, '2026-09-01T10:00:00')]);
    });

    expect(loanIds()).toEqual(['921']);
  });

  it('ignora a falha atrasada dos empréstimos da sessão anterior', async () => {
    const firstLoans = deferred<unknown>();
    api.getUserById
      .mockResolvedValueOnce(mentorado)
      .mockResolvedValueOnce({ ...mentorado, id: 92, nomeCompleto: 'Nova sessão' });
    api.getLoansByUserId.mockReturnValueOnce(firstLoans.promise).mockResolvedValueOnce([]);

    const { rerender } = renderPage();
    expect(await screen.findByText('Mentorado da sessão')).toBeInTheDocument();
    establishTestSession('92', 'Mentorado');
    rerender(page());
    expect(await screen.findByText(/ainda não possui empréstimos/i)).toBeInTheDocument();

    await act(async () => {
      firstLoans.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('Nova sessão')).toBeInTheDocument();
  });
});
