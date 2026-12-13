import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter, useLocation } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { loanFixture, loanProductFixture } from '@/test/fixtures/loan';

import LoanHistory from './LoanHistory';

const loansApi = vi.hoisted(() => ({ getLoansById: vi.fn() }));

vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const produto = (id: number, nomeProduto: string, extra: Record<string, unknown> = {}) => ({
  emprestimoId: 42,
  quantidade: 1,
  produto: { ...loanProductFixture, id, nomeProduto, ...extra },
});

function LocationProbe() {
  const location = useLocation();
  return <div data-testid='location'>{`${location.pathname}${location.search}`}</div>;
}

function renderPage(entry = '/mentee/history/loan?id=42') {
  return render(
    <MemoryRouter initialEntries={[entry]}>
      <Link to='/mentee/history/loan?id=43'>Abrir outro empréstimo</Link>
      <LoanHistory />
      <LocationProbe />
    </MemoryRouter>
  );
}

const productOrder = (...names: string[]) => {
  const rows = within(screen.getByRole('list', { name: 'Produtos selecionados' }))
    .getAllByRole('listitem')
    .map((item) => item.textContent ?? '');
  return names.map((name) => rows.findIndex((row) => row.includes(name)));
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

describe('LoanHistory do mentorado: erro, vazio e dados incompletos', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    loansApi.getLoansById.mockResolvedValue(loanFixture);
  });

  it('apresenta falha da consulta com retorno ao histórico e recupera ao repetir', async () => {
    loansApi.getLoansById
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce(loanFixture);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar o empréstimo');
    expect(screen.queryByText('Selecione um registro para consultar')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar' })).toHaveAttribute(
      'href',
      '/mentee/history/mentoring'
    );

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('oferece navegação segura quando o empréstimo não pertence ao mentorado', async () => {
    loansApi.getLoansById.mockRejectedValue({ response: { status: 403 } });

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(within(alert).queryByRole('button', { name: 'Tentar novamente' })).not.toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Voltar' }));

    expect(screen.getByTestId('location')).toHaveTextContent('/mentee/history/mentoring');
  });

  it('exibe valores neutros para solicitante e produto incompletos', async () => {
    loansApi.getLoansById.mockResolvedValue({
      ...loanFixture,
      solicitante: null,
      produtos: [
        produto(7, '', { tipoProduto: '', quantidade: 0, lote: null }),
      ],
    });

    renderPage();

    const borrower = await screen.findByRole('list', { name: 'Mentorado vinculado' });
    expect(within(borrower).getAllByText('Não informado')).toHaveLength(3);
    const row = within(screen.getByRole('list', { name: 'Produtos selecionados' })).getByRole(
      'listitem'
    );
    expect(within(row).getByText('7')).toBeInTheDocument();
    expect(within(row).getAllByText('Não informado')).toHaveLength(4);
  });

  it('inverte a ordem dos produtos e informa quando a pesquisa não encontra nada', async () => {
    loansApi.getLoansById.mockResolvedValue({
      ...loanFixture,
      produtos: [produto(1, 'Béquer'), produto(2, 'Pipeta')],
    });

    renderPage();

    await screen.findByText('Béquer');
    expect(productOrder('Béquer', 'Pipeta')).toEqual([0, 1]);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));
    expect(productOrder('Béquer', 'Pipeta')).toEqual([1, 0]);

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: 'balão' },
    });
    expect(screen.getByText('Nenhum dado disponível para exibição.')).toBeInTheDocument();
  });

  it('descarta a resposta do empréstimo anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce({ ...loanFixture, id: 43, status: 'Aprovado' });

    renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');

    fireEvent.click(screen.getByRole('link', { name: 'Abrir outro empréstimo' }));
    expect(
      await screen.findByRole('heading', { name: /Histórico de Empréstimo - Aprovado/ })
    ).toBeInTheDocument();

    await act(async () => {
      first.resolve({ ...loanFixture, status: 'Rejeitado' });
    });
    expect(loansApi.getLoansById).toHaveBeenLastCalledWith({ id: 43 });
    expect(
      screen.getByRole('heading', { name: /Histórico de Empréstimo - Aprovado/ })
    ).toBeInTheDocument();
    expect(screen.queryByText(/Rejeitado/)).not.toBeInTheDocument();
  });

  it('ignora a falha atrasada do empréstimo anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    loansApi.getLoansById
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce({ ...loanFixture, id: 43 });

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Abrir outro empréstimo' }));
    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();

    await act(async () => {
      first.reject({ response: { status: 500 } });
    });

    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('Ada Lovelace')).toBeInTheDocument();
  });
});
