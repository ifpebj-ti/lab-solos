import {
  categoriasQuimicas,
  formatos,
  materiais,
  unidadesMedida,
} from '@/mocks/Unidades';

export type MaterialCategory = 'Quimico' | 'Vidraria' | 'Outro';

export interface MaterialExportProduct {
  nomeProduto: string;
  quantidade: number;
  quantidadeMinima: number;
  fornecedor?: string | null;
  localizacaoProduto?: string | null;
  formulaQuimica?: string | null;
  pesoMolecular?: number | null;
  grupo?: string | null;
  unidadeMedida?: string | null;
  dataFabricacao?: string | null;
  dataValidade?: string | null;
  capacidade?: number | null;
  formato?: string | null;
  material?: string | null;
  graduada?: boolean | null;
}

type MaterialField = keyof MaterialExportProduct;
type Option = { value: string; label: string };

export type MaterialColumn = {
  field: MaterialField;
  header: string;
  required?: boolean;
} & (
  | { kind: 'text' | 'integer' | 'decimal' | 'date' | 'boolean' }
  | { kind: 'option'; options: readonly Option[] }
);

export type MaterialSpreadsheetCatalog = Record<
  MaterialCategory,
  readonly MaterialExportProduct[]
>;

type MaterialCategoryDefinition = {
  sheetName: string;
  typeId: number;
  columns: readonly MaterialColumn[];
};

const commonName = {
  field: 'nomeProduto',
  header: 'Nome',
  kind: 'text',
  required: true,
} as const;
const manufacturingDate = {
  field: 'dataFabricacao',
  header: 'Data de Fabricação',
  kind: 'date',
  required: true,
} as const;
const expirationDate = {
  field: 'dataValidade',
  header: 'Data de Validade',
  kind: 'date',
  required: true,
} as const;

const chemicalUnits = unidadesMedida.map((option) => ({
  ...option,
  // A API usa os nomes do enum sem os sublinhados usados pelo seletor antigo.
  value: option.value.replace('_c', 'C'),
}));

export const MATERIAL_CATEGORIES: Record<
  MaterialCategory,
  MaterialCategoryDefinition
> = {
  Quimico: {
    sheetName: 'Químicos',
    typeId: 0,
    columns: [
      commonName,
      {
        field: 'formulaQuimica',
        header: 'Fórmula Química',
        kind: 'text',
        required: true,
      },
      {
        field: 'pesoMolecular',
        header: 'Peso Molecular (g/mol)',
        kind: 'decimal',
      },
      { field: 'fornecedor', header: 'Marca', kind: 'text' },
      {
        field: 'quantidade',
        header: 'Quantidade',
        kind: 'integer',
        required: true,
      },
      {
        field: 'quantidadeMinima',
        header: 'Quantidade Mínima',
        kind: 'integer',
        required: true,
      },
      {
        field: 'localizacaoProduto',
        header: 'Localização do Produto',
        kind: 'text',
      },
      {
        field: 'grupo',
        header: 'Grupo',
        kind: 'option',
        options: categoriasQuimicas.filter(
          ({ value }) => value !== 'Indefinido'
        ),
        required: true,
      },
      {
        field: 'unidadeMedida',
        header: 'Unidade de Medida',
        kind: 'option',
        options: chemicalUnits,
        required: true,
      },
      manufacturingDate,
      expirationDate,
    ],
  },
  Vidraria: {
    sheetName: 'Vidrarias',
    typeId: 1,
    columns: [
      commonName,
      { field: 'fornecedor', header: 'Fornecedor/Marca', kind: 'text' },
      { field: 'quantidade', header: 'Quantidade (Un)', kind: 'integer' },
      {
        field: 'quantidadeMinima',
        header: 'Quantidade Mínima (Un)',
        kind: 'integer',
      },
      {
        field: 'capacidade',
        header: 'Capacidade (ml)',
        kind: 'decimal',
        required: true,
      },
      { field: 'localizacaoProduto', header: 'Localização', kind: 'text' },
      {
        field: 'formato',
        header: 'Categoria',
        kind: 'option',
        options: formatos,
      },
      {
        field: 'material',
        header: 'Material',
        kind: 'option',
        options: materiais,
      },
      { field: 'graduada', header: 'Graduada', kind: 'boolean' },
    ],
  },
  Outro: {
    sheetName: 'Outros',
    typeId: 2,
    columns: [
      commonName,
      { field: 'fornecedor', header: 'Fornecedor', kind: 'text' },
      {
        field: 'quantidade',
        header: 'Quantidade',
        kind: 'integer',
        required: true,
      },
      {
        field: 'quantidadeMinima',
        header: 'Quantidade Mínima',
        kind: 'integer',
        required: true,
      },
      { field: 'localizacaoProduto', header: 'Localização', kind: 'text' },
      manufacturingDate,
      expirationDate,
    ],
  },
};

export const MATERIAL_CATEGORY_ORDER: readonly MaterialCategory[] = [
  'Quimico',
  'Vidraria',
  'Outro',
];

export function materialFieldLabel(
  category: MaterialCategory,
  campo: string
): string {
  const normalizedField = campo.toLowerCase();
  return (
    MATERIAL_CATEGORIES[category].columns.find(
      ({ field }) => field.toLowerCase() === normalizedField
    )?.header ??
    (normalizedField === 'datavalidadeconfirmada'
      ? expirationDate.header
      : campo)
  );
}
