import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, useNavigate } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import VerificationPage from './VerificationPage';

const productApi = vi.hoisted(() => ({
  getProductById: vi.fn(),
  getProductHistoricoSaida: vi.fn(),
}));

vi.mock('@/integration/Product', () => productApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));
vi.mock('@/components/modals/ProductEditModal', () => ({
  default: ({
    isOpen,
    onSuccess,
  }: {
    isOpen: boolean;
    onSuccess?: () => void;
  }) =>
    isOpen ? (
      <div role='dialog' aria-label='Editar Produto'>
        <button type='button' onClick={onSuccess}>
          Concluir edição
        </button>
      </div>
    ) : null,
}));
vi.mock('recharts', () => ({
  CartesianGrid: () => null,
  Line: () => null,
  LineChart: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
  XAxis: () => null,
  YAxis: () => null,
}));
vi.mock('@/components/ui/chart', () => ({
  ChartContainer: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
  ChartTooltip: () => null,
  ChartTooltipContent: () => null,
}));

type Perfil = 'admin' | 'mentor' | 'mentee';

const criarProduto = (overrides: Record<string, unknown> = {}) => ({
  id: 42,
  catmat: 'CAT-1',
  nomeProduto: 'Ácido sulfúrico',
  fornecedor: 'Marca A',
  tipoProduto: 'Quimico',
  formulaQuimica: 'H₂SO₄',
  pesoMolecular: 98.079,
  grupo: 'Acido',
  unidadeMedida: 'Litro',
  quantidade: 3,
  quantidadeMinima: 1,
  dataFabricacao: '2026-01-10',
  dataValidade: '2027-01-10',
  status: 'Disponivel',
  ...overrides,
});

const historico = (overrides: Record<string, unknown> = {}) => ({
  produtoId: 42,
  nomeProduto: 'Ácido sulfúrico',
  tipoProduto: 'Quimico',
  estoqueAtual: 3,
  unidadeMedida: 'Litro',
  totalEmprestimos: 0,
  totalQuantidadeEmprestada: 0,
  historico: [],
  ...overrides,
});

const falhaDoServidor = () => ({
  isAxiosError: true,
  response: { status: 503, data: { message: 'RESPOSTA_REMOTA' } },
});

function TrocarProduto({ perfil }: { perfil: Perfil }) {
  const navigate = useNavigate();
  return (
    <button type='button' onClick={() => navigate(`/${perfil}/verification?id=43`)}>
      Trocar produto
    </button>
  );
}

const renderizar = (perfil: Perfil, id = 42) =>
  render(
    <MemoryRouter initialEntries={[`/${perfil}/verification?id=${id}`]}>
      <VerificationPage userType={perfil} />
      <TrocarProduto perfil={perfil} />
    </MemoryRouter>
  );

const adiado = <T,>() => {
  let resolver!: (valor: T) => void;
  let rejeitar!: (erro: unknown) => void;
  const promessa = new Promise<T>((resolve, reject) => {
    resolver = resolve;
    rejeitar = reject;
  });
  return { promessa, resolver, rejeitar };
};

describe('VerificationPage: falhas, corridas e variações por perfil', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    productApi.getProductById.mockResolvedValue(criarProduto());
    productApi.getProductHistoricoSaida.mockResolvedValue(historico());
  });

  afterEach(() => {
    vi.unstubAllEnvs();
    vi.restoreAllMocks();
  });

  it('mostra a falha do produto com retorno e recarrega ao tentar novamente', async () => {
    productApi.getProductById
      .mockRejectedValueOnce(falhaDoServidor())
      .mockResolvedValueOnce(criarProduto());
    renderizar('admin');

    const alerta = await screen.findByRole('alert');
    expect(alerta).not.toHaveTextContent('RESPOSTA_REMOTA');
    expect(screen.getByRole('link', { name: 'Voltar' })).toHaveAttribute(
      'href',
      '/admin/search-material'
    );
    expect(productApi.getProductHistoricoSaida).not.toHaveBeenCalled();

    fireEvent.click(within(alerta).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Ácido sulfúrico')).toBeInTheDocument();
    expect(productApi.getProductById).toHaveBeenCalledTimes(2);
  });

  it('mantém o produto e mostra a falha do histórico separadamente', async () => {
    productApi.getProductHistoricoSaida
      .mockRejectedValueOnce(falhaDoServidor())
      .mockResolvedValueOnce(historico({ totalEmprestimos: 4 }));
    renderizar('mentor');

    const alerta = await screen.findByRole('alert');
    expect(screen.getByText('Ácido sulfúrico')).toBeInTheDocument();
    expect(screen.queryByText('Total de Empréstimos')).not.toBeInTheDocument();

    fireEvent.click(within(alerta).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Total de Empréstimos')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('ignora a falha tardia da URL anterior enquanto a nova consulta ainda carrega', async () => {
    const antigo = adiado<unknown>();
    const novo = adiado<unknown>();
    productApi.getProductById.mockImplementation(({ id }: { id: number }) =>
      id === 42 ? antigo.promessa : novo.promessa
    );
    renderizar('admin');
    await waitFor(() => expect(productApi.getProductById).toHaveBeenCalledWith({ id: 42 }));

    fireEvent.click(screen.getByRole('button', { name: 'Trocar produto' }));
    await waitFor(() => expect(productApi.getProductById).toHaveBeenCalledWith({ id: 43 }));

    antigo.rejeitar(falhaDoServidor());
    await antigo.promessa.catch(() => undefined);
    expect(screen.getByText('Carregando...')).toBeInTheDocument();

    novo.resolver(undefined);

    expect(await screen.findByText('Produto não encontrado.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it.each([
    ['sucesso', (pendente: ReturnType<typeof adiado<unknown>>) => pendente.resolver(historico({ totalEmprestimos: 99 }))],
    ['falha', (pendente: ReturnType<typeof adiado<unknown>>) => pendente.rejeitar(falhaDoServidor())],
  ])('ignora o histórico tardio de uma URL anterior (%s)', async (_caso, concluir) => {
    const antigo = adiado<unknown>();
    productApi.getProductById.mockImplementation(({ id }: { id: number }) =>
      Promise.resolve(criarProduto({ id, nomeProduto: `Produto ${id}` }))
    );
    productApi.getProductHistoricoSaida.mockImplementation(({ id }: { id: number }) =>
      id === 42 ? antigo.promessa : Promise.resolve(historico({ totalEmprestimos: 7 }))
    );
    renderizar('mentee');
    await waitFor(() =>
      expect(productApi.getProductHistoricoSaida).toHaveBeenCalledWith({ id: 42 })
    );

    fireEvent.click(screen.getByRole('button', { name: 'Trocar produto' }));
    expect(await screen.findByText('Produto 43')).toBeInTheDocument();
    expect(await screen.findByText('7')).toBeInTheDocument();

    concluir(antigo);
    await antigo.promessa.catch(() => undefined);
    await Promise.resolve();
    expect(screen.queryByText('99')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('mostra N/A para grupo e situação ausentes e categoria vazia de vidraria sem formato', async () => {
    productApi.getProductById.mockResolvedValueOnce(
      criarProduto({ formulaQuimica: '  ', grupo: null, status: undefined })
    );
    const { unmount } = renderizar('admin');

    expect(await screen.findByText('Status Atual')).toBeInTheDocument();
    expect(screen.getAllByText('N/A')).toHaveLength(3);
    expect(screen.queryAllByText('Fórmula')).toHaveLength(0);
    unmount();

    productApi.getProductById.mockResolvedValueOnce(
      criarProduto({
        tipoProduto: 'Vidraria',
        formulaQuimica: '',
        formato: undefined,
        altura: 'Indefinido',
      })
    );
    renderizar('admin');

    expect(await screen.findAllByText('Categoria')).not.toHaveLength(0);
    expect(screen.getAllByText('Fornecedor')).not.toHaveLength(0);
    expect(screen.queryAllByText('Altura')).toHaveLength(0);
  });

  it.each(['mentor', 'mentee'] as const)(
    'exibe fórmula e peso molecular do químico para o perfil %s',
    async (perfil) => {
      renderizar(perfil);

      expect(await screen.findByText('H₂SO₄')).toBeInTheDocument();
      expect(screen.getAllByText('Fórmula')).not.toHaveLength(0);
      expect(screen.getAllByText('Peso Molecular (g/mol)')).not.toHaveLength(0);
      expect(screen.getAllByText('Grupo')).not.toHaveLength(0);
      expect(screen.queryByRole('button', { name: 'Editar Produto' })).not.toBeInTheDocument();
    }
  );

  it.each(['mentor', 'mentee'] as const)(
    'omite a fórmula vazia mas mantém o peso molecular do químico para o perfil %s',
    async (perfil) => {
      productApi.getProductById.mockResolvedValueOnce(
        criarProduto({ formulaQuimica: '' })
      );
      renderizar(perfil);

      expect(await screen.findAllByText('Peso Molecular (g/mol)')).not.toHaveLength(0);
      expect(screen.queryAllByText('Fórmula')).toHaveLength(0);
      expect(screen.getAllByText('Grupo')).not.toHaveLength(0);
    }
  );

  it('recarrega o produto depois de uma edição concluída', async () => {
    productApi.getProductById
      .mockResolvedValueOnce(criarProduto())
      .mockResolvedValueOnce(criarProduto({ nomeProduto: 'Ácido sulfúrico 98%' }));
    renderizar('admin');

    fireEvent.click(await screen.findByRole('button', { name: 'Editar Produto' }));
    fireEvent.click(screen.getByRole('button', { name: 'Concluir edição' }));

    expect(await screen.findByText('Ácido sulfúrico 98%')).toBeInTheDocument();
    expect(productApi.getProductById).toHaveBeenLastCalledWith({ id: 42 });
  });

  it.each([
    ['test', false],
    ['development', true],
  ])(
    'mantém os dados exibidos quando a recarga após edição falha (NODE_ENV=%s)',
    async (ambiente, registraDepuracao) => {
      vi.stubEnv('NODE_ENV', ambiente);
      const depuracao = vi.spyOn(console, 'debug').mockImplementation(() => undefined);
      const falha = falhaDoServidor();
      productApi.getProductById
        .mockResolvedValueOnce(criarProduto())
        .mockRejectedValueOnce(falha);
      renderizar('admin');

      fireEvent.click(await screen.findByRole('button', { name: 'Editar Produto' }));
      fireEvent.click(screen.getByRole('button', { name: 'Concluir edição' }));

      await waitFor(() => expect(productApi.getProductById).toHaveBeenCalledTimes(2));
      await Promise.resolve();
      expect(screen.getByText('Ácido sulfúrico')).toBeInTheDocument();
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
      if (registraDepuracao) {
        await waitFor(() =>
          expect(depuracao).toHaveBeenCalledWith(
            'Erro ao recarregar dados do produto',
            falha
          )
        );
      } else {
        expect(depuracao).not.toHaveBeenCalled();
      }
    }
  );
});
