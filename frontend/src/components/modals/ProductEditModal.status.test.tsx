import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import ProductEditModal from './ProductEditModal';

const updateProductMock = vi.hoisted(() => vi.fn());
const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/integration/Product', () => ({
  updateProduct: updateProductMock,
}));

vi.mock('@/components/hooks/use-toast', () => ({
  toast: toastMock,
}));

type ProdutoDoModal = Parameters<typeof ProductEditModal>[0]['product'];

const OPCOES_DE_STATUS = [
  'Disponível',
  'Em Uso',
  'Danificado',
  'Emprestado',
  'Esgotado',
  'Vencido',
  'Perdido',
];

// Status que o backend pode devolver (enum StatusProduto ou valor numérico)
// e que não aparecem entre as opções do modal.
const STATUS_FORA_DAS_OPCOES: Array<[string, string | number]> = [
  ['Solicitado', 'Solicitado'],
  ['Indefinido', 'Indefinido'],
  ['numérico', 3],
];

const criarProduto = (status: string | number): ProdutoDoModal => ({
  id: 7,
  nomeProduto: 'Béquer',
  quantidade: 1,
  quantidadeMinima: 1,
  status,
});

const renderizar = (status: string | number) =>
  render(
    <ProductEditModal isOpen onClose={vi.fn()} product={criarProduto(status)} />
  );

const salvar = () =>
  fireEvent.click(screen.getByRole('button', { name: /Salvar/ }));

// Dentro de um <form>, o Radix Select espelha o valor num <select> nativo oculto
// com um <option> por item da lista (e um vazio quando o valor é '').
const selectNativoDoStatus = () => {
  const select = screen.getByRole('dialog').querySelector('select');
  if (!select) throw new Error('select nativo do status não encontrado');
  return select;
};

// Caminho do usuário: abrir a lista e clicar no item. Com duas cópias de
// @radix-ui/react-focus-scope, o Dialog e o Select disputam o foco e a pilha
// estoura aqui.
const escolherStatus = async (rotulo: string) => {
  fireEvent.click(screen.getByRole('combobox', { name: 'Status' }));
  fireEvent.click(await screen.findByRole('option', { name: rotulo }));
};

describe('ProductEditModal: status fora das opções', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    updateProductMock.mockReset();
    updateProductMock.mockResolvedValue({});
    // APIs que o Radix Select usa ao abrir a lista e o jsdom não implementa.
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

  it.each(STATUS_FORA_DAS_OPCOES)(
    'editar só o nome de um produto com status %s envia apenas o nome',
    async (_descricao, status) => {
      renderizar(status);

      fireEvent.change(screen.getByLabelText('Nome do Produto'), {
        target: { value: 'Béquer 2' },
      });
      salvar();

      await waitFor(() => expect(updateProductMock).toHaveBeenCalledOnce());
      expect(updateProductMock).toHaveBeenCalledWith({
        id: 7,
        operations: [{ op: 'replace', path: '/nomeProduto', value: 'Béquer 2' }],
      });
    }
  );

  it.each(STATUS_FORA_DAS_OPCOES)(
    'salvar sem alterações um produto com status %s avisa e não chama a API',
    async (_descricao, status) => {
      renderizar(status);

      salvar();

      await waitFor(() =>
        expect(toastMock).toHaveBeenCalledWith(
          expect.objectContaining({ title: 'Nenhuma alteração detectada' })
        )
      );
      expect(updateProductMock).not.toHaveBeenCalled();
    }
  );

  it.each([
    ['Disponivel', 'Vencido', 'Vencido'],
    ['Solicitado', 'EmUso', 'Em Uso'],
    ['Indefinido', 'Perdido', 'Perdido'],
  ])(
    'escolher explicitamente uma opção a partir de %s envia replace /status com %s',
    async (statusAtual, valorEscolhido, rotulo) => {
      renderizar(statusAtual);

      await escolherStatus(rotulo);
      expect(screen.getByRole('combobox', { name: 'Status' })).toHaveTextContent(rotulo);
      salvar();

      await waitFor(() => expect(updateProductMock).toHaveBeenCalledOnce());
      expect(updateProductMock).toHaveBeenCalledWith({
        id: 7,
        operations: [{ op: 'replace', path: '/status', value: valorEscolhido }],
      });
    }
  );

  it.each(STATUS_FORA_DAS_OPCOES)(
    'com status %s continua exibindo só as 7 opções atuais',
    (_descricao, status) => {
      renderizar(status);

      const opcoes = Array.from(selectNativoDoStatus().options);
      expect(opcoes.map((opcao) => opcao.textContent)).toEqual(OPCOES_DE_STATUS);
    }
  );
});
