import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { loanFixture, loanProductFixture } from '@/test/fixtures/loan';

import ReturnLoan from './ReturnLoan';

const loansApi = vi.hoisted(() => ({
  getLoansById: vi.fn(),
  returnLoan: vi.fn(),
}));
const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/hooks/use-toast', () => ({ toast: toastMock }));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const approvedLoan = {
  ...loanFixture,
  id: 42,
  status: 'Aprovado',
  dataPrevistaDevolucao: null,
};

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const renderPage = (entry = '/admin/return/loan?id=42') =>
  render(
    <MemoryRouter initialEntries={[entry]}>
      <Link to='/admin/return/loan?id=43'>Outro empréstimo</Link>
      <ReturnLoan />
    </MemoryRouter>
  );

describe('ReturnLoan: dados incompletos e respostas concorrentes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    loansApi.getLoansById.mockResolvedValue(approvedLoan);
    loansApi.returnLoan.mockResolvedValue(undefined);
  });

  it('mostra valores neutros para solicitante, unidade e lote ausentes', async () => {
    loansApi.getLoansById.mockResolvedValue({
      ...approvedLoan,
      solicitante: null,
      produtos: [
        {
          emprestimoId: 42,
          quantidade: 1,
          produto: { ...loanProductFixture, unidadeMedida: null, lote: null },
        },
        {
          emprestimoId: 42,
          quantidade: 1,
          produto: {
            ...loanProductFixture,
            id: 102,
            nomeProduto: 'Peneira',
            tipoProduto: 'Outro',
            lote: null,
          },
        },
      ],
    });

    renderPage();

    expect(await screen.findByText('Devolução de Empréstimo')).toBeInTheDocument();
    expect(screen.getAllByText('Não informado').length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText('Não Corresponde')).toBeInTheDocument();
    expect(screen.getByText('Não informada')).toBeInTheDocument();

    const chemicals = screen.getByRole('list', { name: 'Químicos' });
    expect(within(chemicals).getAllByText('Não informado')).toHaveLength(2);
    const others = screen.getByRole('list', { name: 'Outros' });
    expect(within(others).getByText('Peneira')).toBeInTheDocument();
    expect(within(others).getByText('Não informado')).toBeInTheDocument();
  });

  it('não confirma a devolução quando a reconsulta posterior falha', async () => {
    loansApi.getLoansById
      .mockResolvedValueOnce(approvedLoan)
      .mockRejectedValueOnce({ response: { status: 503 } });

    renderPage();

    fireEvent.click(await screen.findByRole('button', { name: 'Registrar Devolução' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o empréstimo'
    );
    expect(loansApi.returnLoan).toHaveBeenCalledWith(42);
    expect(toastMock).not.toHaveBeenCalled();
  });

  it('descarta o empréstimo anterior quando a URL muda durante a consulta', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce({ ...approvedLoan, id: 43, dataDevolucao: '2026-09-10T10:00:00Z' });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro empréstimo' }));
    expect(await screen.findByText('Devolvido')).toBeInTheDocument();
    expect(loansApi.getLoansById).toHaveBeenLastCalledWith({ id: 43 });

    await act(async () => {
      first.resolve(approvedLoan);
    });

    expect(screen.getByText('Devolvido')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Registrar Devolução' })).not.toBeInTheDocument();
  });

  it('ignora a falha atrasada do empréstimo anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce({ ...approvedLoan, id: 43 });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outro empréstimo' }));
    expect(await screen.findByText('Devolução de Empréstimo')).toBeInTheDocument();

    await act(async () => {
      first.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Registrar Devolução' })).toBeEnabled();
  });
});
