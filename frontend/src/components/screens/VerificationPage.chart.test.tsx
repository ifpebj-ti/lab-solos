import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type {
  HistoricoSaidaItem,
  HistoricoSaidaProdutoResponse,
} from '@/integration/Product';
import VerificationPage from './VerificationPage';

const productApi = vi.hoisted(() => ({
  getProductById: vi.fn(),
  getProductHistoricoSaida: vi.fn(),
}));

vi.mock('@/integration/Product', () => productApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));
vi.mock('@/components/modals/ProductEditModal', () => ({
  default: () => null,
}));

const CHART_WIDTH = 800;
const CHART_HEIGHT = 320;

const product = {
  catmat: 'CAT-7',
  unidadeMedida: 'g',
  estadoFisico: 1,
  cor: 1,
  odor: 1,
  densidade: 1,
  pesoMolecular: 58.44,
  grauPureza: 'PA',
  formulaQuimica: 'NaCl',
  grupo: 'Sal',
  id: 7,
  nomeProduto: 'Cloreto de sódio',
  fornecedor: 'Marca sintética',
  tipoProduto: 'Quimico',
  quantidade: 500,
  quantidadeMinima: 50,
  dataFabricacao: null,
  dataValidade: null,
  localizacaoProduto: 'Armário 2',
  status: 1,
  ultimaModificacao: '2026-09-01',
  loteId: 3,
  lote: 'L-3',
  emprestimo: null,
  capacidade: 0,
  altura: null,
  formato: null,
  graduada: 'Não',
  material: 'Plástico',
};

function saida(
  emprestimoId: number,
  dataSaida: string,
  quantidadeEmprestada: number
): HistoricoSaidaItem {
  return {
    emprestimoId,
    dataSaida,
    quantidadeEmprestada,
    unidadeMedida: 'g',
    lote: 'L-3',
    solicitanteNome: 'Pessoa sintética',
  };
}

function historicoCom(
  historico: HistoricoSaidaItem[]
): HistoricoSaidaProdutoResponse {
  return {
    produtoId: 7,
    nomeProduto: 'Cloreto de sódio',
    tipoProduto: 'Quimico',
    unidadeMedida: 'g',
    totalEmprestimos: historico.length,
    totalQuantidadeEmprestada: historico.reduce(
      (total, item) => total + item.quantidadeEmprestada,
      0
    ),
    historico,
  };
}

function retangulo(width: number, height: number): DOMRect {
  return {
    x: 0,
    y: 0,
    top: 0,
    left: 0,
    right: width,
    bottom: height,
    width,
    height,
    toJSON: () => ({}),
  } as DOMRect;
}

// O jsdom não mede layout: o ResponsiveContainer precisa de um tamanho e de
// um ResizeObserver para desenhar o gráfico real do recharts, e o texto dos
// eixos precisa de uma largura plausível para não ser tratado como sobreposto.
function simularLayoutDoGrafico() {
  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    }
  );
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(
    function (this: HTMLElement) {
      return this.id === 'recharts_measurement_span'
        ? retangulo(8 * (this.textContent?.length ?? 0), 12)
        : retangulo(CHART_WIDTH, CHART_HEIGHT);
    }
  );
  vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockReturnValue(
    CHART_WIDTH
  );
  vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockReturnValue(
    CHART_HEIGHT
  );
}

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/admin/verification?id=7']}>
      <VerificationPage userType='admin' />
    </MemoryRouter>
  );
}

async function findChartCard() {
  const title = await screen.findByText('Gráfico de Uso');
  return title.closest('.rounded-xl') as HTMLElement;
}

// Sob carga, o ResponsiveContainer só desenha depois de medir o contêiner;
// espera o gráfico existir antes de mover o cursor.
const ESPERA_GRAFICO = { timeout: 5000 };

async function hoverChartAt(container: HTMLElement, chartX: number) {
  const wrapper = await waitFor(() => {
    const element = container.querySelector('.recharts-wrapper');
    expect(element).not.toBeNull();
    return element as Element;
  }, ESPERA_GRAFICO);
  fireEvent.mouseMove(wrapper, {
    clientX: chartX,
    clientY: CHART_HEIGHT / 2,
    pageX: chartX,
    pageY: CHART_HEIGHT / 2,
  });
}

// Cada caso encadeia até quatro esperas de ESPERA_GRAFICO; o limite do caso
// precisa ser maior que o padrão de 5 s para a espera esgotar antes dele.
const LIMITE_CASO_GRAFICO = 15000;

describe('VerificationPage: gráfico de uso', { timeout: LIMITE_CASO_GRAFICO }, () => {
  beforeEach(() => {
    vi.clearAllMocks();
    simularLayoutDoGrafico();
    productApi.getProductById.mockResolvedValue(product);
  });

  it('desenha a série mensal com a cor configurada e o eixo abreviado', async () => {
    productApi.getProductHistoricoSaida.mockResolvedValue(
      historicoCom([
        saida(1, '2026-03-10T12:00:00', 30),
        saida(2, '2026-01-15T12:00:00', 20),
        saida(3, '2026-03-20T12:00:00', 15),
      ])
    );

    renderPage();

    const card = await findChartCard();
    const chart = card.querySelector('[data-chart]') as HTMLElement;
    expect(chart).not.toBeNull();
    expect(chart.dataset.chart).toMatch(/^chart-/);

    const style = chart.querySelector('style');
    expect(style?.innerHTML).toContain(
      `[data-chart=${chart.dataset.chart}]`
    );
    expect(style?.innerHTML).toContain(
      '--color-desktop: hsl(var(--chart-1));'
    );
    expect(style?.innerHTML).toContain(`.dark [data-chart=${chart.dataset.chart}]`);

    await waitFor(
      () => expect(card.querySelector('.recharts-line-curve')).not.toBeNull(),
      ESPERA_GRAFICO
    );
    const ticks = Array.from(
      card.querySelectorAll('.recharts-xAxis .recharts-cartesian-axis-tick-value')
    ).map((tick) => tick.textContent);
    expect(ticks).toEqual(['jan', 'mar']);
    expect(
      screen.queryByText(
        'Nenhum dado de histórico encontrado para gerar o gráfico.'
      )
    ).not.toBeInTheDocument();
  });

  it('mostra no tooltip o rótulo da série e o total do mês sob o cursor', async () => {
    productApi.getProductHistoricoSaida.mockResolvedValue(
      historicoCom([
        saida(1, '2026-01-15T12:00:00', 1200),
        saida(2, '2026-02-10T12:00:00', 30),
        saida(3, '2026-02-20T12:00:00', 15),
      ])
    );

    renderPage();
    const card = await findChartCard();

    await hoverChartAt(card, CHART_WIDTH - 20);

    const tooltip = card.querySelector('.recharts-tooltip-wrapper');
    expect(tooltip).not.toBeNull();
    const content = within(tooltip as HTMLElement);
    expect(await content.findByText('Desktop', {}, ESPERA_GRAFICO)).toBeInTheDocument();
    expect(content.getByText('45')).toBeInTheDocument();
    // hideLabel: o mês não aparece como título do tooltip.
    expect(content.queryByText('fevereiro')).not.toBeInTheDocument();

    const indicator = (tooltip as HTMLElement).querySelector(
      '[style*="--color-bg"]'
    ) as HTMLElement;
    expect(indicator).not.toBeNull();
    expect(indicator.className).toContain('h-2.5 w-2.5');

    await hoverChartAt(card, 100);
    expect(await content.findByText(
      (1200).toLocaleString(),
      {},
      ESPERA_GRAFICO
    )).toBeInTheDocument();
  });

  it('mantém o rótulo da série no tooltip de um mês com total zero', async () => {
    productApi.getProductHistoricoSaida.mockResolvedValue(
      historicoCom([saida(1, '2026-05-02T12:00:00', 0)])
    );

    renderPage();
    const card = await findChartCard();

    await hoverChartAt(card, CHART_WIDTH / 2);

    const tooltip = card.querySelector('.recharts-tooltip-wrapper');
    const content = within(tooltip as HTMLElement);
    expect(await content.findByText('Desktop', {}, ESPERA_GRAFICO)).toBeInTheDocument();
    // O total zero continua legível; o estilo do número não é verificado
    // aqui porque `item.value && ...` em chart.tsx trata 0 como ausente.
    expect(tooltip).toHaveTextContent(/^Desktop\s*0$/);
  });

  it('troca o gráfico pelo estado vazio quando não há saídas', async () => {
    productApi.getProductHistoricoSaida.mockResolvedValue(historicoCom([]));

    renderPage();

    expect(
      await screen.findByText(
        'Nenhum dado de histórico encontrado para gerar o gráfico.'
      )
    ).toBeInTheDocument();
    expect(document.querySelector('[data-chart]')).toBeNull();
    expect(document.querySelector('.recharts-wrapper')).toBeNull();
  });
});
