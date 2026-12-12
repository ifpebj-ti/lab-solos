import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import AllLoans from './AllLoans';

const loansApi = vi.hoisted(() => ({ getAllLoans: vi.fn() }));
vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const loan = (id: number, status: string, extra: Record<string, unknown> = {}) => ({
  id,
  dataRealizacao: `2026-09-0${id % 10}T10:00:00`,
  dataDevolucao: '',
  dataAprovacao: null,
  status,
  produtos: [{ id: 1 }],
  solicitante: { id: 1, nomeCompleto: `Solicitante ${id}`, email: 'a@test.invalid' },
  aprovador: { id: 2, nomeCompleto: 'Responsável', email: 'b@test.invalid' },
  ...extra,
});

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/admin/all-loans']}>
      <AllLoans />
    </MemoryRouter>
  );

const records = () =>
  within(screen.getByRole('list', { name: 'Todos os empréstimos' })).queryAllByRole('listitem');

const requesters = () =>
  records().map((record) => record.textContent?.match(/Solicitante \d+/)?.[0]);

const followUp = (title: string) =>
  screen.getByText(title).closest('article') as HTMLElement;

describe('AllLoans: filtros, ordem e dados incompletos', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Element.prototype.scrollIntoView = vi.fn();
    loansApi.getAllLoans.mockResolvedValue([
      loan(1, 'Aprovado'),
      loan(2, 'Pendente'),
      loan(3, 'Rejeitado'),
    ]);
  });

  it('exibe carregamento antes da primeira resposta', () => {
    loansApi.getAllLoans.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');
  });

  it('conta os empréstimos por status e sinaliza as solicitações pendentes', async () => {
    renderPage();

    await screen.findByText('Solicitante 1');
    expect(within(followUp('Aprovados')).getByText('+1')).toBeInTheDocument();
    expect(within(followUp('Pendentes')).getByText('+1')).toBeInTheDocument();
    expect(within(followUp('Rejeitados')).getByText('+1')).toBeInTheDocument();
    expect(screen.getByText('Solicitações de Empréstimo').parentElement).toHaveTextContent('1');
  });

  it('inverte a ordem da lista', async () => {
    renderPage();

    await screen.findByText('Solicitante 1');
    expect(requesters()).toEqual(['Solicitante 1', 'Solicitante 2', 'Solicitante 3']);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));

    expect(requesters()).toEqual(['Solicitante 3', 'Solicitante 2', 'Solicitante 1']);
  });

  it('filtra pelo status selecionado', async () => {
    renderPage();
    await screen.findByText('Solicitante 1');

    fireEvent.click(screen.getByRole('combobox'));
    fireEvent.click(await screen.findByRole('option', { name: 'Rejeitado' }));

    expect(requesters()).toEqual(['Solicitante 3']);
  });

  it('distingue pesquisa sem resultado de um sistema sem empréstimos', async () => {
    renderPage();
    await screen.findByText('Solicitante 1');

    fireEvent.change(screen.getByRole('textbox', { name: 'Pesquisar' }), {
      target: { value: 'cancelado' },
    });

    expect(
      screen.getByText('Nenhum empréstimo encontrado para os filtros aplicados.')
    ).toBeInTheDocument();
    expect(
      screen.queryByText('Os empréstimos aparecerão aqui quando usuários realizarem solicitações.')
    ).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Paginação' })).not.toBeInTheDocument();
  });

  it('mostra textos neutros para responsável, itens e status ausentes', async () => {
    loansApi.getAllLoans.mockResolvedValue([
      loan(4, '', { aprovador: null, solicitante: null, produtos: [] }),
    ]);

    renderPage();

    const [record] = await screen.findAllByRole('listitem');
    expect(within(record).getAllByText('Nome não disponível')).toHaveLength(2);
    expect(within(record).getByText('Quantidade não disponível')).toBeInTheDocument();
    expect(within(record).getByText('Status não disponível')).toBeInTheDocument();
  });
});
