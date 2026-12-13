import type * as React from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import ProductEditModal from './ProductEditModal';

vi.mock('@/integration/Product', () => ({ updateProduct: vi.fn() }));
vi.mock('@/components/hooks/use-toast', () => ({ toast: vi.fn() }));

const onClose = vi.fn();

const produto = {
  id: 7,
  nomeProduto: 'Béquer',
  quantidade: 1,
  quantidadeMinima: 1,
  status: 'Disponivel',
};

const elemento = (isOpen: boolean) => (
  <ProductEditModal isOpen={isOpen} onClose={onClose} product={produto} />
);

let rerenderizar: (ui: React.ReactElement) => void;

const renderizar = () => {
  const resultado = render(elemento(true));
  rerenderizar = resultado.rerender;
};

// O Dialog modal usa pointer-events: none no body enquanto está aberto; o
// defeito era a trava continuar depois de o modal fechar.
const expectBodyReleasedAfterClosing = () => {
  rerenderizar(elemento(false));
  expect(document.body.style.pointerEvents).not.toBe('none');
};

const abrirLista = async () => {
  fireEvent.click(screen.getByRole('combobox', { name: 'Status' }));
  await screen.findByRole('listbox');
};

describe('ProductEditModal: fechar a lista de status sem fechar o modal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Element.prototype.scrollIntoView = vi.fn();
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        unobserve() {}
        disconnect() {}
      }
    );
  });

  it('Escape fecha só a lista e preserva o valor editado', async () => {
    renderizar();
    fireEvent.change(screen.getByLabelText(/Localização/i), {
      target: { value: 'Prateleira editada' },
    });
    await abrirLista();

    fireEvent.keyDown(document, { key: 'Escape' });

    await waitFor(() => expect(screen.queryByRole('listbox')).toBeNull());
    expect(onClose).not.toHaveBeenCalled();
    expect(screen.getByRole('dialog')).toBeTruthy();
    expect(screen.getByLabelText(/Localização/i)).toHaveProperty(
      'value',
      'Prateleira editada'
    );
    expectBodyReleasedAfterClosing();
  });

  it('pointerdown fora fecha só a lista e não trava o body', async () => {
    renderizar();
    await abrirLista();

    fireEvent.pointerDown(document.body);

    await waitFor(() => expect(screen.queryByRole('listbox')).toBeNull());
    expect(onClose).not.toHaveBeenCalled();
    expect(screen.getByRole('dialog')).toBeTruthy();
    expectBodyReleasedAfterClosing();
  });
});
