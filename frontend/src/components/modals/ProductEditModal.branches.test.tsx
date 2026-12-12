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

const criarProduto = (overrides: Partial<ProdutoDoModal> = {}): ProdutoDoModal => ({
  id: 7,
  catmat: 'CAT-7',
  nomeProduto: 'Béquer de vidro',
  quantidade: 10,
  quantidadeMinima: 2,
  fornecedor: 'Labon',
  localizacaoProduto: 'Estante A1',
  dataFabricacao: '2026-01-01T00:00:00.000Z',
  dataValidade: '2027-01-01T00:00:00.000Z',
  status: 'Disponivel',
  ...overrides,
});

const erroDeValidacao = (fieldErrors: Record<string, string[]>) => ({
  name: 'ApplicationError',
  category: 'validation',
  message: 'validation failed',
  fieldErrors,
  retryable: false,
});

const salvar = () =>
  fireEvent.click(screen.getByRole('button', { name: /Salvar/ }));

describe('ProductEditModal: ramos de formulário e de resposta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    updateProductMock.mockReset();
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

  it('carrega o produto só quando o diálogo é aberto', () => {
    const produto = criarProduto();
    const { rerender } = render(
      <ProductEditModal isOpen={false} onClose={vi.fn()} product={produto} />
    );

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    rerender(<ProductEditModal isOpen onClose={vi.fn()} product={produto} />);

    expect(screen.getByRole('dialog', { name: 'Editar Produto' })).toBeInTheDocument();
    expect(screen.getByLabelText('Nome do Produto')).toHaveValue('Béquer de vidro');
    expect(screen.getByLabelText('Quantidade')).toHaveValue(10);
  });

  it('valida campos de um produto sem dados, foca o primeiro inválido e envia o cadastro completo', async () => {
    updateProductMock.mockResolvedValue({});
    const onSuccess = vi.fn();
    const onClose = vi.fn();
    render(
      <ProductEditModal
        isOpen
        onClose={onClose}
        onSuccess={onSuccess}
        product={{ id: 9 }}
      />
    );

    const nome = screen.getByLabelText('Nome do Produto');
    const quantidade = screen.getByLabelText('Quantidade');
    const quantidadeMinima = screen.getByLabelText('Quantidade Mínima');
    expect(nome).toHaveValue('');
    expect(quantidade).toHaveValue(null);
    expect(screen.getByLabelText('CATMAT')).toHaveValue('');
    expect(screen.getByLabelText('Marca')).toHaveValue('');
    expect(screen.getByLabelText('Localização')).toHaveValue('');
    expect(screen.getByLabelText('Data de Fabricação')).toHaveValue('');
    expect(screen.getByLabelText('Data de Validade')).toHaveValue('');
    expect(screen.getByRole('combobox', { name: 'Status' })).toHaveTextContent(
      'Selecione o status'
    );

    fireEvent.change(nome, { target: { value: '   ' } });
    fireEvent.change(quantidade, { target: { value: '-1' } });
    fireEvent.change(quantidadeMinima, { target: { value: '-2' } });
    fireEvent.change(screen.getByLabelText('Data de Validade'), {
      target: { value: '31/13/2027' },
    });
    salvar();

    expect(await screen.findByText('Informe o nome do produto.')).toBeInTheDocument();
    expect(screen.getByText('Informe uma quantidade válida.')).toBeInTheDocument();
    expect(screen.getByText('Informe uma quantidade mínima válida.')).toBeInTheDocument();
    expect(
      screen.getByText('Data de Validade inválida. Use dd/mm/aaaa.')
    ).toBeInTheDocument();
    expect(nome).toHaveAttribute('aria-invalid', 'true');
    expect(quantidade).toHaveAttribute('aria-describedby', 'quantidade-error');
    await waitFor(() => expect(nome).toHaveFocus());
    expect(updateProductMock).not.toHaveBeenCalled();

    fireEvent.change(nome, { target: { value: 'Pipeta graduada' } });
    expect(screen.queryByText('Informe o nome do produto.')).not.toBeInTheDocument();
    fireEvent.change(quantidade, { target: { value: '3' } });
    fireEvent.change(quantidadeMinima, { target: { value: '1' } });
    fireEvent.change(screen.getByLabelText('Data de Validade'), {
      target: { value: '30/09/2030' },
    });
    salvar();

    await waitFor(() => expect(onSuccess).toHaveBeenCalledOnce());
    expect(updateProductMock).toHaveBeenCalledExactlyOnceWith({
      id: 9,
      operations: [
        { op: 'replace', path: '/nomeProduto', value: 'Pipeta graduada' },
        { op: 'replace', path: '/quantidade', value: 3 },
        { op: 'replace', path: '/quantidadeMinima', value: 1 },
        { op: 'replace', path: '/dataValidade', value: '2030-09-30' },
      ],
    });
    expect(onClose).toHaveBeenCalledOnce();
    expect(toastMock).toHaveBeenCalledWith({
      title: 'Produto atualizado',
      description: 'As informações do produto foram atualizadas com sucesso.',
    });
  });

  it('grava quantidade nova e data informada para produto sem data original', async () => {
    updateProductMock.mockResolvedValue({});
    render(
      <ProductEditModal
        isOpen
        onClose={vi.fn()}
        product={criarProduto({ dataFabricacao: null, dataValidade: undefined })}
      />
    );

    fireEvent.change(screen.getByLabelText('Data de Fabricação'), {
      target: { value: '15/04/2026' },
    });
    fireEvent.change(screen.getByLabelText('Quantidade'), { target: { value: '12' } });
    salvar();

    await waitFor(() => expect(updateProductMock).toHaveBeenCalledOnce());
    expect(updateProductMock).toHaveBeenCalledWith({
      id: 7,
      operations: [
        { op: 'replace', path: '/quantidade', value: 12 },
        { op: 'replace', path: '/dataFabricacao', value: '2026-04-15' },
      ],
    });
  });

  it('mostra campo desconhecido do servidor como erro geral e ignora listas vazias', async () => {
    updateProductMock.mockRejectedValue(
      erroDeValidacao({ loteInterno: ['Lote recusado pelo servidor.'], nome: [] })
    );
    render(<ProductEditModal isOpen onClose={vi.fn()} product={criarProduto()} />);

    const nome = screen.getByLabelText('Nome do Produto');
    fireEvent.change(nome, { target: { value: 'Béquer alterado' } });
    salvar();

    const alerta = await screen.findByText('Lote recusado pelo servidor.');
    expect(alerta).toHaveAttribute('id', 'operations-error');
    expect(alerta).toHaveAttribute('role', 'alert');
    expect(nome).toHaveAttribute('aria-invalid', 'false');
    expect(nome).toHaveValue('Béquer alterado');
  });

  it('mantém o formulário sem erros de campo quando o servidor só devolve listas vazias', async () => {
    updateProductMock.mockRejectedValue(erroDeValidacao({ nome: [] }));
    render(<ProductEditModal isOpen onClose={vi.fn()} product={criarProduto()} />);

    fireEvent.change(screen.getByLabelText('Nome do Produto'), {
      target: { value: 'Outro nome' },
    });
    salvar();

    await waitFor(() =>
      expect(toastMock).toHaveBeenCalledWith(
        expect.objectContaining({ variant: 'destructive' })
      )
    );
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Salvar Alterações' })).toBeEnabled()
    );
  });

  it('ignora um segundo envio do formulário enquanto o primeiro está pendente', async () => {
    let liberar!: () => void;
    updateProductMock.mockImplementation(
      () => new Promise<void>((resolve) => { liberar = resolve; })
    );
    render(<ProductEditModal isOpen onClose={vi.fn()} product={criarProduto()} />);

    const nome = screen.getByLabelText('Nome do Produto');
    fireEvent.change(nome, { target: { value: 'Nome pendente' } });
    salvar();
    expect(await screen.findByRole('button', { name: /Salvando/ })).toBeDisabled();

    fireEvent.submit(nome.closest('form')!);

    expect(updateProductMock).toHaveBeenCalledTimes(1);
    liberar();
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Salvar Alterações' })).toBeEnabled()
    );
  });
});
