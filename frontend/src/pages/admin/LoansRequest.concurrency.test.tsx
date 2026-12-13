import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import LoansRequest from './LoansRequest';

const loansApi = vi.hoisted(() => ({
  approveLoan: vi.fn(),
  getAllLoans: vi.fn(),
  rejectLoan: vi.fn(),
}));
const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/hooks/use-toast', () => ({ toast: toastMock }));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const pedido = (id: number, nomeCompleto: string) => ({
  id,
  dataRealizacao: '2026-09-01T10:00:00',
  dataPrevistaDevolucao: null,
  dataDevolucao: null,
  dataAprovacao: null,
  status: 'Pendente',
  produtos: [],
  solicitante: { id, nomeCompleto, email: `${id}@example.invalid` },
  aprovador: null,
});

describe('LoansRequest: uma decisão por vez', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    loansApi.getAllLoans.mockResolvedValue([pedido(71, 'Ana Silva'), pedido(72, 'Bruno Lima')]);
  });

  it('não inicia outra decisão enquanto a anterior está em andamento', async () => {
    let concluirAprovacao: () => void = () => {};
    loansApi.approveLoan.mockReturnValue(
      new Promise<void>((resolve) => {
        concluirAprovacao = resolve;
      })
    );
    loansApi.rejectLoan.mockResolvedValue(undefined);

    render(
      <MemoryRouter initialEntries={['/admin/loans-request']}>
        <LoansRequest />
      </MemoryRouter>
    );

    fireEvent.click(await screen.findByRole('button', { name: 'Aprovar Ana Silva' }));
    expect(screen.getByRole('button', { name: 'Aprovar Ana Silva' })).toBeDisabled();

    const outraDecisao = screen.getByRole('button', { name: 'Recusar Bruno Lima' });
    expect(outraDecisao).toBeEnabled();
    fireEvent.click(outraDecisao);

    expect(loansApi.rejectLoan).not.toHaveBeenCalled();

    concluirAprovacao();
    await waitFor(() =>
      expect(toastMock).toHaveBeenCalledWith(
        expect.objectContaining({ title: 'Solicitação aceita' })
      )
    );
    expect(loansApi.approveLoan).toHaveBeenCalledWith(71);
    expect(loansApi.rejectLoan).not.toHaveBeenCalled();
  });
});
