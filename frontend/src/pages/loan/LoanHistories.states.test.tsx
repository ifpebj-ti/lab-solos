import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import LoanHistories from './LoanHistories';

const classApi = vi.hoisted(() => ({ getLoansByDependentes: vi.fn() }));

vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

describe('LoanHistories: dados incompletos', () => {
  beforeEach(() => vi.clearAllMocks());

  it('identifica empréstimo sem solicitante como não informado', async () => {
    classApi.getLoansByDependentes.mockResolvedValue([
      {
        id: 501,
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
      <MemoryRouter initialEntries={['/loan/histories']}>
        <LoanHistories />
      </MemoryRouter>
    );

    const record = within(
      await screen.findByRole('list', { name: 'Histórico de Empréstimos' })
    ).getByRole('listitem');
    expect(within(record).getByText('Não informado')).toBeInTheDocument();
  });
});
