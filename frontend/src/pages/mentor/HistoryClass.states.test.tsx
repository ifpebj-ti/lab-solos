import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import HistoryClass from './HistoryClass';

const classApi = vi.hoisted(() => ({ getLoansByDependentes: vi.fn() }));

vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

describe('HistoryClass: dados incompletos', () => {
  beforeEach(() => vi.clearAllMocks());

  it('identifica empréstimo sem solicitante como não informado', async () => {
    classApi.getLoansByDependentes.mockResolvedValue([
      {
        id: 601,
        dataRealizacao: '2026-09-01T10:00:00',
        dataDevolucao: null,
        dataAprovacao: null,
        status: 'Pendente',
        produtos: [],
        solicitante: null,
        aprovador: null,
      },
    ]);

    render(
      <MemoryRouter initialEntries={['/mentor/history/class']}>
        <HistoryClass />
      </MemoryRouter>
    );

    const record = within(
      await screen.findByRole('list', { name: 'Histórico da turma' })
    ).getByRole('listitem');
    expect(within(record).getByText('Não informado')).toBeInTheDocument();
    expect(within(record).getByRole('link', { name: '601' })).toHaveAttribute(
      'href',
      '/mentor/history/loan?id=601'
    );
  });
});
