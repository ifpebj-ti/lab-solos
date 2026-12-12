import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { loanFixture, loanProductFixture } from '@/test/fixtures/loan';

import LoanHistory from './LoanHistory';

const loansApi = vi.hoisted(() => ({
  approveLoan: vi.fn(),
  getLoansById: vi.fn(),
  rejectLoan: vi.fn(),
  returnLoan: vi.fn(),
}));

vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/hooks/use-toast', () => ({ toast: vi.fn() }));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const renderPage = (entry = '/admin/history/loan?id=42') =>
  render(
    <MemoryRouter initialEntries={[entry]}>
      <Link to='/admin/history/loan?id=43'>Outro empréstimo</Link>
      <Link to='/admin/history/loan'>Sem seleção</Link>
      <LoanHistory />
    </MemoryRouter>
  );

describe('LoanHistory: quantidades ausentes e troca de URL durante a consulta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    loansApi.getLoansById.mockResolvedValue(loanFixture);
  });

  it('indica quantidade não informada quando o item não traz quantidade', async () => {
    loansApi.getLoansById.mockResolvedValue({
      ...loanFixture,
      produtos: [{ emprestimoId: 42, quantidade: 0, produto: loanProductFixture }],
    });

    renderPage();

    const products = await screen.findByRole('list', { name: 'Produtos selecionados' });
    const record = within(products).getByRole('listitem');
    expect(record).toHaveTextContent('Produto sintético');
    expect(within(record).getByText('Não informado')).toBeInTheDocument();
  });

  it('ignora a falha atrasada do empréstimo anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce({ ...loanFixture, id: 43, status: 'Aprovado' });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro empréstimo' }));
    expect(
      await screen.findByRole('heading', { name: /Histórico de Empréstimo - Aprovado/ })
    ).toBeInTheDocument();

    await act(async () => {
      first.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(loansApi.getLoansById).toHaveBeenLastCalledWith({ id: 43 });
  });

  it('abandona a consulta pendente quando a URL deixa de indicar um empréstimo', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById.mockReturnValueOnce(first.promise);

    renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');

    fireEvent.click(screen.getByRole('link', { name: 'Sem seleção' }));

    expect(await screen.findByText('Selecione um registro para consultar')).toBeInTheDocument();
    await act(async () => {
      first.resolve(loanFixture);
    });
    expect(screen.getByText('Selecione um registro para consultar')).toBeInTheDocument();
    expect(loansApi.getLoansById).toHaveBeenCalledTimes(1);
  });
});
