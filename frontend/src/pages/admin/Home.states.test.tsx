import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { establishTestSession } from '@/test/session';

import Home from './Home';

const mocks = vi.hoisted(() => ({
  getDependentesForApproval: vi.fn(),
  getAllLoans: vi.fn(),
  getAlertProducts: vi.fn(),
}));

vi.mock('@/integration/Class', () => ({
  getDependentesForApproval: mocks.getDependentesForApproval,
}));
vi.mock('@/integration/Loans', () => ({ getAllLoans: mocks.getAllLoans }));
vi.mock('@/integration/Product', () => ({ getAlertProducts: mocks.getAlertProducts }));

describe('Home administrativa: pendência sem solicitante', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    establishTestSession('7', 'Administrador');
    mocks.getDependentesForApproval.mockResolvedValue([]);
    mocks.getAlertProducts.mockResolvedValue([]);
  });

  it('apresenta o pedido selecionado sem inventar o nome do solicitante', async () => {
    mocks.getAllLoans.mockResolvedValue([
      { id: 702, status: 'Pendente', solicitante: null },
    ]);

    render(
      <MemoryRouter initialEntries={['/admin?id=702']}>
        <Home />
      </MemoryRouter>
    );

    expect(await screen.findByText('Pedido #702')).toBeInTheDocument();
    expect(screen.queryByText(/^Solicitante:/)).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Analisar solicitação' })).toHaveAttribute(
      'href',
      '/admin/loans-request?id=702'
    );
  });
});
