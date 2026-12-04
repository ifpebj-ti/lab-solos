import type { Cell, CellValue, Row, Workbook } from 'exceljs';
import {
  isAbsentCivilDate,
  isCivilDate,
  parseCivilDateInput,
} from '@/function/date';
import {
  MATERIAL_CATEGORIES,
  MATERIAL_CATEGORY_ORDER,
  type MaterialCategory,
  type MaterialColumn,
  type MaterialExportProduct,
  type MaterialSpreadsheetCatalog,
} from './columns';

export {
  MATERIAL_CATEGORIES,
  MATERIAL_CATEGORY_ORDER,
  materialFieldLabel,
} from './columns';
export type {
  MaterialCategory,
  MaterialExportProduct,
  MaterialSpreadsheetCatalog,
} from './columns';

const MIME_XLSX =
  'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
export const MATERIAL_SPREADSHEET_MAX_BYTES = 2 * 1024 * 1024;
export const MATERIAL_SPREADSHEET_MAX_ROWS = 500;

const EXAMPLE_SHEET_NAME = 'Exemplo';

const templateExamples: Record<MaterialCategory, MaterialExportProduct> = {
  Quimico: {
    nomeProduto: 'Cloreto de sódio',
    formulaQuimica: 'NaCl',
    pesoMolecular: 58.443,
    fornecedor: 'Marca Exemplo',
    quantidade: 500,
    quantidadeMinima: 100,
    localizacaoProduto: 'Armário 1',
    grupo: 'Sal',
    unidadeMedida: 'Grama',
    dataFabricacao: '2026-04-15',
    dataValidade: '2030-09-30',
  },
  Vidraria: {
    nomeProduto: 'Béquer',
    fornecedor: 'Marca Exemplo',
    quantidade: 12,
    quantidadeMinima: 4,
    capacidade: 250,
    localizacaoProduto: 'Prateleira 2',
    formato: 'Cilindrica',
    material: 'VidroBorossilicato',
    graduada: true,
  },
  Outro: {
    nomeProduto: 'Luvas de proteção',
    fornecedor: 'Fornecedor Exemplo',
    quantidade: 50,
    quantidadeMinima: 10,
    localizacaoProduto: 'Armário 3',
    dataFabricacao: '2026-04-15',
    dataValidade: '2030-09-30',
  },
};

const numberFormats: Record<MaterialColumn['kind'], string> = {
  text: '@',
  option: '@',
  boolean: '@',
  integer: '0',
  decimal: '0.##########',
  date: 'dd/mm/yyyy',
};

export type MaterialImportProduct = {
  [Field in keyof MaterialExportProduct]: NonNullable<
    MaterialExportProduct[Field]
  >;
} & {
  tipo: MaterialCategory;
  dataValidadeConfirmada?: string;
};

export interface MaterialImportRow {
  linha: number;
  produto: MaterialImportProduct;
}

export interface MaterialSpreadsheetIssue {
  linha: number;
  campo: string;
  mensagem: string;
}

export class MaterialSpreadsheetError extends Error {
  readonly issues: MaterialSpreadsheetIssue[];

  constructor(message: string, issues: MaterialSpreadsheetIssue[] = []) {
    super(message);
    this.name = 'MaterialSpreadsheetError';
    this.issues = issues;
  }
}

const optionToken = (value: string) => value.toLowerCase().replace(/_/g, '');

function findOption(
  column: Extract<MaterialColumn, { kind: 'option' }>,
  text: string
) {
  const token = optionToken(text);
  return column.options.find(
    ({ value, label }) =>
      optionToken(value) === token || label.toLowerCase() === token
  );
}

function isPresentCivilDate(value: string) {
  return isCivilDate(value) && !isAbsentCivilDate(value);
}

function formatForWorkbook(
  value: MaterialExportProduct[keyof MaterialExportProduct],
  column: MaterialColumn
): CellValue {
  if (value == null) return null;

  if (column.kind === 'date' && typeof value === 'string') {
    return isPresentCivilDate(value)
      ? new Date(`${value}T00:00:00.000Z`)
      : null;
  }

  if (column.kind === 'option' && typeof value === 'string') {
    return findOption(column, value)?.label ?? value;
  }

  if (column.kind === 'boolean' && typeof value === 'boolean') {
    return value ? 'Sim' : 'Não';
  }

  return value;
}

async function newWorkbook() {
  const { default: ExcelJS } = await import('exceljs');
  return new ExcelJS.Workbook();
}

function addMaterialSheet(
  workbook: Workbook,
  category: MaterialCategory,
  products?: readonly MaterialExportProduct[],
  sheetName = MATERIAL_CATEGORIES[category].sheetName
) {
  const { columns } = MATERIAL_CATEGORIES[category];
  const worksheet = workbook.addWorksheet(sheetName, {
    views: [{ state: 'frozen', ySplit: 1 }],
  });

  worksheet.columns = columns.map((column) => ({
    header: column.header,
    key: column.field,
    width: Math.max(18, column.header.length + 3),
    style: { numFmt: numberFormats[column.kind] },
  }));
  worksheet.getRow(1).font = { bold: true };

  if (products) {
    for (const product of products) {
      worksheet.addRow(
        columns.map((column) =>
          formatForWorkbook(product[column.field], column)
        )
      );
    }
    return worksheet;
  }

  columns.forEach((column, index) => {
    if (column.kind === 'date') {
      worksheet.getCell(1, index + 1).note =
        'Use dd/mm/aaaa. Exemplo: 15/04/2026.';
    }

    const options =
      column.kind === 'option'
        ? column.options.map(({ label }) => label)
        : column.kind === 'boolean'
          ? ['Sim', 'Não']
          : [];
    if (options.length === 0) return;

    worksheet.getCell(1, index + 1).note =
      `Valores aceitos: ${options.join(', ')}.`;

    for (let row = 2; row <= MATERIAL_SPREADSHEET_MAX_ROWS + 1; row += 1) {
      worksheet.getCell(row, index + 1).dataValidation = {
        type: 'list',
        allowBlank: !column.required,
        formulae: [`"${options.join(',')}"`],
      };
    }
  });
  return worksheet;
}

export async function createMaterialTemplate(
  category: MaterialCategory
): Promise<ArrayBuffer> {
  const workbook = await newWorkbook();
  addMaterialSheet(workbook, category);
  const example = addMaterialSheet(
    workbook,
    category,
    [templateExamples[category]],
    EXAMPLE_SHEET_NAME
  );
  const { columns, sheetName } = MATERIAL_CATEGORIES[category];
  example.mergeCells(4, 1, 4, columns.length);
  const instructions = example.getCell('A4');
  instructions.value = `Use este exemplo como referência. Preencha seus dados na aba ${sheetName}.`;
  instructions.alignment = { wrapText: true, vertical: 'middle' };
  example.getRow(4).height = 24;
  if (columns.some(({ kind }) => kind === 'date')) {
    example.mergeCells(5, 1, 5, columns.length);
    example.getCell('A5').value = 'Datas no formato dd/mm/aaaa.';
  }
  return workbook.xlsx.writeBuffer();
}

export async function createMaterialExport(
  catalog: MaterialSpreadsheetCatalog
): Promise<ArrayBuffer> {
  const workbook = await newWorkbook();
  for (const category of MATERIAL_CATEGORY_ORDER) {
    addMaterialSheet(workbook, category, catalog[category]);
  }
  return workbook.xlsx.writeBuffer();
}

async function saveWorkbook(content: Promise<ArrayBuffer>, name: string) {
  const [buffer, { default: FileSaver }] = await Promise.all([
    content,
    import('file-saver'),
  ]);
  FileSaver.saveAs(new Blob([buffer], { type: MIME_XLSX }), name);
}

export function downloadMaterialTemplate(
  category: MaterialCategory
): Promise<void> {
  return saveWorkbook(
    createMaterialTemplate(category),
    `modelo-${MATERIAL_CATEGORIES[category].sheetName.toLowerCase()}.xlsx`
  );
}

export function downloadMaterialExport(
  catalog: MaterialSpreadsheetCatalog
): Promise<void> {
  return saveWorkbook(createMaterialExport(catalog), 'materiais.xlsx');
}

function isBlankCell(cell: Cell) {
  const { value } = cell;
  return (
    !cell.isMerged &&
    (value == null || (typeof value === 'string' && value.trim() === ''))
  );
}

function readCivilDate(value: CellValue): string | undefined {
  if (value instanceof Date && Number.isFinite(value.getTime())) {
    const [date, time] = value.toISOString().split('T');
    if (time === '00:00:00.000Z' && isPresentCivilDate(date)) return date;
  }

  if (typeof value === 'string') {
    return isPresentCivilDate(value) ? value : parseCivilDateInput(value);
  }
}

function readNumber(
  value: CellValue,
  integerOnly: boolean
): number | undefined {
  if (typeof value === 'string' && /^[+-]?\d+(?:[.,]\d+)?$/.test(value)) {
    value = Number(value.replace(',', '.'));
  }

  if (
    typeof value === 'number' &&
    Number.isFinite(value) &&
    (!integerOnly || Number.isInteger(value))
  ) {
    return value;
  }
}

function readBoolean(value: CellValue): boolean | undefined {
  if (typeof value === 'boolean') return value;
  if (typeof value !== 'string') return undefined;
  const text = value.toLowerCase();
  if (text === 'sim') return true;
  if (text === 'não' || text === 'nao') return false;
}

function invalidCellMessage(column: MaterialColumn) {
  switch (column.kind) {
    case 'date':
      return 'Informe uma data válida no formato dd/mm/aaaa.';
    case 'integer':
      return 'Informe um número inteiro.';
    case 'decimal':
      return 'Informe um número válido.';
    case 'boolean':
      return 'Informe Sim ou Não.';
    case 'option':
      return 'Selecione uma das opções indicadas no modelo.';
    case 'text':
      return 'Informe um texto.';
  }
}

function readCell(
  cell: Cell,
  column: MaterialColumn
): string | number | boolean | undefined {
  if (cell.isMerged) return undefined;

  const value = typeof cell.value === 'string' ? cell.value.trim() : cell.value;
  switch (column.kind) {
    case 'date':
      return readCivilDate(value);
    case 'integer':
      return readNumber(value, true);
    case 'decimal':
      return readNumber(value, false);
    case 'boolean':
      return readBoolean(value);
    case 'option':
      return typeof value === 'string'
        ? findOption(column, value)?.value
        : undefined;
    case 'text':
      return typeof value === 'string' ? value : undefined;
  }
}

function extraCells(row: Row, columnCount: number): Cell[] {
  const cells: Cell[] = [];
  row.eachCell((cell, index) => {
    if (index > columnCount && !isBlankCell(cell)) cells.push(cell);
  });
  return cells;
}

function readDataRow(
  row: Row,
  category: MaterialCategory,
  columns: readonly MaterialColumn[],
  issues: MaterialSpreadsheetIssue[]
): MaterialImportRow {
  const produto: MaterialImportProduct = {
    tipo: category,
    nomeProduto: '',
    quantidade: 0,
    quantidadeMinima: 0,
  };

  columns.forEach((column, index) => {
    const cell = row.getCell(index + 1);
    if (isBlankCell(cell)) {
      if (column.required) {
        issues.push({
          linha: row.number,
          campo: column.field,
          mensagem: 'Preencha este campo.',
        });
      }
      return;
    }

    const value = readCell(cell, column);
    if (value === undefined) {
      issues.push({
        linha: row.number,
        campo: column.field,
        mensagem: invalidCellMessage(column),
      });
    } else {
      Object.assign(produto, { [column.field]: value });
    }
  });

  for (const cell of extraCells(row, columns.length)) {
    issues.push({
      linha: row.number,
      campo: cell.address.replace(/\d+$/, ''),
      mensagem: 'Remova o valor da coluna fora do modelo.',
    });
  }

  return { linha: row.number, produto };
}

async function openUpload(file: Pick<File, 'name' | 'size' | 'arrayBuffer'>) {
  if (!file.name.toLowerCase().endsWith('.xlsx')) {
    throw new MaterialSpreadsheetError(
      'Selecione um arquivo no formato .xlsx.'
    );
  }
  if (file.size > MATERIAL_SPREADSHEET_MAX_BYTES) {
    throw new MaterialSpreadsheetError(
      'Selecione um arquivo .xlsx de até 2 MiB.'
    );
  }

  const workbook = await newWorkbook();
  try {
    await workbook.xlsx.load(await file.arrayBuffer());
  } catch {
    throw new MaterialSpreadsheetError(
      'Não foi possível ler o arquivo .xlsx. Use uma cópia do modelo.'
    );
  }
  return workbook;
}

export async function readMaterialSpreadsheet(
  category: MaterialCategory,
  file: Pick<File, 'name' | 'size' | 'arrayBuffer'>
): Promise<MaterialImportRow[]> {
  const { sheetName, columns } = MATERIAL_CATEGORIES[category];
  const workbook = await openUpload(file);
  const dataSheets = workbook.worksheets.filter(
    ({ name }) => name !== EXAMPLE_SHEET_NAME
  );
  const [worksheet] = dataSheets;
  if (dataSheets.length !== 1 || worksheet.name !== sheetName) {
    throw new MaterialSpreadsheetError(
      `Use um arquivo com a aba ${sheetName} e, se houver, a aba Exemplo do modelo.`
    );
  }

  const header = worksheet.getRow(1);
  if (
    columns.some((column, index) => {
      const cell = header.getCell(index + 1);
      return cell.isMerged || cell.value !== column.header;
    }) ||
    extraCells(header, columns.length).length > 0
  ) {
    throw new MaterialSpreadsheetError(
      `Os cabeçalhos devem corresponder ao modelo de ${sheetName}.`
    );
  }

  const rows: Row[] = [];
  worksheet.eachRow((row, index) => {
    if (index === 1 || rows.length > MATERIAL_SPREADSHEET_MAX_ROWS) return;
    let filled = false;
    row.eachCell((cell) => {
      filled ||= !isBlankCell(cell);
    });
    if (filled) rows.push(row);
  });

  if (!rows.length)
    throw new MaterialSpreadsheetError(
      'Preencha ao menos uma linha do modelo.'
    );
  if (rows.length > MATERIAL_SPREADSHEET_MAX_ROWS) {
    throw new MaterialSpreadsheetError(
      `Importe até ${MATERIAL_SPREADSHEET_MAX_ROWS} linhas por arquivo.`
    );
  }

  const issues: MaterialSpreadsheetIssue[] = [];
  const materials = rows.map((row) =>
    readDataRow(row, category, columns, issues)
  );
  if (issues.length) {
    throw new MaterialSpreadsheetError(
      'Corrija as linhas indicadas antes de importar a planilha.',
      issues
    );
  }
  return materials;
}
