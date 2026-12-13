import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import MentoringHistoryAdm from './MentoringHistoryAdm';

const usersApi = vi.hoisted(() => ({ getUserById: vi.fn() }));
const loansApi = vi.hoisted(() => ({ getLoansByUserId: vi.fn() }));

vi.mock('@/integration/Users', () => usersApi);
vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const usuario = (id: number, nomeCompleto: string) => ({
  id,
  nomeCompleto,
  email: `${id}@example.invalid`,
  telefone: null,
  dataIngresso: '2026-09-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentorado',
  tipoUsuario: 'Academico',
  cidade: 'Belo Jardim',
  curso: 'ES',
  instituicao: 'IFPE',
  responsavel: null,
});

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

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/admin/history/mentoring?id=71']}>
      <Link to='/admin/history/mentoring?id=72'>Outro usuário</Link>
      <MentoringHistoryAdm />
    </MemoryRouter>
  );

const loanIds = () =>
  within(screen.getByRole('list', { name: 'Histórico de mentorados' }))
    .queryAllByRole('link')
    .map((link) => link.textContent);

describe('MentoringHistoryAdm: contrato, ordem e respostas concorrentes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    usersApi.getUserById.mockResolvedValue(usuario(71, 'Usuário 71'));
    loansApi.getLoansByUserId.mockResolvedValue([]);
  });

  it('trata usuário fora do contrato como falha sem buscar empréstimos', async () => {
    usersApi.getUserById.mockResolvedValue({ ...usuario(71, 'Usuário 71'), instituicao: null });

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o usuário'
    );
    expect(screen.queryByText('Usuário 71')).not.toBeInTheDocument();
    expect(loansApi.getLoansByUserId).not.toHaveBeenCalled();
  });

  it('inverte a ordem por data e distingue filtro sem resultado', async () => {
    loansApi.getLoansByUserId.mockResolvedValue([
      emprestimo(712, '2026-09-05T10:00:00'),
      emprestimo(711, '2026-09-02T10:00:00'),
    ]);

    renderPage();

    await screen.findByRole('link', { name: '711' });
    expect(loanIds()).toEqual(['711', '712']);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));
    expect(loanIds()).toEqual(['712', '711']);

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: '1999' },
    });
    expect(
      screen.getByText('Nenhum empréstimo encontrado para os filtros aplicados.')
    ).toBeInTheDocument();
  });

  it('descarta os empréstimos do usuário anterior quando a URL muda', async () => {
    const firstLoans = deferred<unknown>();
    usersApi.getUserById
      .mockResolvedValueOnce(usuario(71, 'Usuário 71'))
      .mockResolvedValueOnce(usuario(72, 'Usuário 72'));
    loansApi.getLoansByUserId
      .mockReturnValueOnce(firstLoans.promise)
      .mockResolvedValueOnce([emprestimo(721, '2026-09-03T10:00:00')]);

    renderPage();
    expect(await screen.findByText('Usuário 71')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('link', { name: 'Outro usuário' }));
    expect(await screen.findByRole('link', { name: '721' })).toBeInTheDocument();

    await act(async () => {
      firstLoans.resolve([emprestimo(711, '2026-09-02T10:00:00')]);
    });

    expect(loanIds()).toEqual(['721']);
    expect(screen.getByText('Usuário 72')).toBeInTheDocument();
  });

  it('ignora a falha atrasada dos empréstimos do usuário anterior', async () => {
    const firstLoans = deferred<unknown>();
    usersApi.getUserById
      .mockResolvedValueOnce(usuario(71, 'Usuário 71'))
      .mockResolvedValueOnce(usuario(72, 'Usuário 72'));
    loansApi.getLoansByUserId
      .mockReturnValueOnce(firstLoans.promise)
      .mockResolvedValueOnce([]);

    renderPage();
    expect(await screen.findByText('Usuário 71')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('link', { name: 'Outro usuário' }));
    expect(
      await screen.findByText('Este usuário ainda não possui empréstimos registrados.')
    ).toBeInTheDocument();

    await act(async () => {
      firstLoans.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('Usuário 72')).toBeInTheDocument();
  });

  it('ignora a falha atrasada do usuário anterior', async () => {
    const firstUser = deferred<unknown>();
    usersApi.getUserById
      .mockReturnValueOnce(firstUser.promise)
      .mockResolvedValueOnce(usuario(72, 'Usuário 72'));

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro usuário' }));
    expect(await screen.findByText('Usuário 72')).toBeInTheDocument();

    await act(async () => {
      firstUser.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(loansApi.getLoansByUserId).toHaveBeenCalledTimes(1);
  });
});
