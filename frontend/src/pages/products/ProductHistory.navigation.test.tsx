import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import ProductHistoryPage from './ProductHistory';

const productApi = vi.hoisted(() => ({
  getProductHistoricoSaida: vi.fn(),
}));

vi.mock('@/integration/Product', () => productApi);

function OpenOtherProductHistory() {
  const navigate = useNavigate();
  return (
    <button type='button' onClick={() => navigate('/admin/products/8/history')}>
      Abrir outro histórico
    </button>
  );
}

describe('ProductHistory: contrato do identificador', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it.each(['0', '-1', '1.5', '1e2', '2147483648', 'texto'])(
    'não consulta id inválido %s', async (id) => {
      render(
        <MemoryRouter initialEntries={[`/admin/products/${id}/history`]}>
          <Routes>
            <Route path='/admin/products/:id/history' element={<ProductHistoryPage />} />
          </Routes>
        </MemoryRouter>
      );

      expect(await screen.findByRole('alert')).toHaveTextContent(
        'Não foi possível carregar o histórico do produto'
      );
      expect(productApi.getProductHistoricoSaida).not.toHaveBeenCalled();
    }
  );

  it('descarta a falha de uma consulta antiga depois de abrir outro produto', async () => {
    let rejectOldRequest!: (error: Error) => void;
    productApi.getProductHistoricoSaida.mockImplementation(({ id }: { id: number }) =>
      id === 7
        ? new Promise((_, reject) => {
            rejectOldRequest = reject;
          })
        : Promise.resolve({
            produtoId: 8,
            nomeProduto: 'Produto atual',
            tipoProduto: 'Vidraria',
            estoqueAtual: 1,
            unidadeMedida: 'unidade',
            historico: [],
            totalEmprestimos: 0,
            totalQuantidadeEmprestada: 0,
          })
    );

    render(
      <MemoryRouter initialEntries={['/admin/products/7/history']}>
        <Routes>
          <Route
            path='/admin/products/:id/history'
            element={
              <>
                <ProductHistoryPage />
                <OpenOtherProductHistory />
              </>
            }
          />
        </Routes>
      </MemoryRouter>
    );

    await waitFor(() =>
      expect(productApi.getProductHistoricoSaida).toHaveBeenCalledWith({ id: 7 })
    );
    fireEvent.click(screen.getByRole('button', { name: 'Abrir outro histórico' }));
    expect(await screen.findByText('Produto atual')).toBeInTheDocument();

    rejectOldRequest(new Error('Falha atrasada'));
    await waitFor(() =>
      expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    );
    expect(screen.getByText('Produto atual')).toBeInTheDocument();
  });
});
