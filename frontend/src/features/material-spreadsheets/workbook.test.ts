import ExcelJS, { type Worksheet } from 'exceljs';
import { describe, expect, it, vi } from 'vitest';
import {
  MATERIAL_SPREADSHEET_MAX_BYTES,
  MATERIAL_SPREADSHEET_MAX_ROWS,
  createMaterialTemplate,
  downloadMaterialTemplate,
  downloadMaterialExport,
  materialFieldLabel,
  createMaterialExport,
  readMaterialSpreadsheet,
} from '.';

const definitions = [
  [
    'Quimico',
    'Químicos',
    [
      'Nome',
      'Fórmula Química',
      'Peso Molecular (g/mol)',
      'Marca',
      'Quantidade',
      'Quantidade Mínima',
      'Localização do Produto',
      'Grupo',
      'Unidade de Medida',
      'Data de Fabricação',
      'Data de Validade',
    ],
  ],
  [
    'Vidraria',
    'Vidrarias',
    [
      'Nome',
      'Fornecedor/Marca',
      'Quantidade (Un)',
      'Quantidade Mínima (Un)',
      'Capacidade (ml)',
      'Localização',
      'Categoria',
      'Material',
      'Graduada',
    ],
  ],
  [
    'Outro',
    'Outros',
    [
      'Nome',
      'Fornecedor',
      'Quantidade',
      'Quantidade Mínima',
      'Localização',
      'Data de Fabricação',
      'Data de Validade',
    ],
  ],
] as const;

async function openWorkbook(bytes: ArrayBuffer) {
  const workbook = new ExcelJS.Workbook();
  await workbook.xlsx.load(bytes);
  return workbook;
}

function readHeaders(sheet?: Worksheet) {
  const values: unknown[] = [];
  sheet?.getRow(1).eachCell((cell) => values.push(cell.value));
  return values;
}

describe('planilhas de materiais', () => {
  it.each(definitions)(
    'gera um modelo de %s com a aba de cadastro vazia e um exemplo preenchido',
    async (category, title, headers) => {
      const workbook = await openWorkbook(
        await createMaterialTemplate(category)
      );
      expect(workbook.worksheets.map((sheet) => sheet.name)).toEqual([
        title,
        'Exemplo',
      ]);
      const data = workbook.getWorksheet(title)!;
      const example = workbook.getWorksheet('Exemplo')!;
      expect(readHeaders(data)).toEqual(headers);
      expect(readHeaders(example)).toEqual(headers);
      expect(data.getRow(2).hasValues).toBe(false);
      expect(example.getRow(2).actualCellCount).toBe(headers.length);
      headers.forEach((header, index) => {
        const exampleCell = example.getCell(2, index + 1);
        if (!header.startsWith('Data de ')) return;
        expect(exampleCell.type).toBe(ExcelJS.ValueType.Date);
        expect(exampleCell.numFmt).toBe('dd/mm/yyyy');
      });
    }
  );

  it('exporta as três abas na ordem mesmo com uma categoria vazia', async () => {
    const workbook = await openWorkbook(
      await createMaterialExport({
        Quimico: [
          { nomeProduto: 'Cloreto', quantidade: 4, quantidadeMinima: 1 },
        ],
        Vidraria: [
          { nomeProduto: 'Béquer', quantidade: 2, quantidadeMinima: 1 },
        ],
        Outro: [],
      })
    );

    expect(workbook.worksheets.map((sheet) => sheet.name)).toEqual([
      'Químicos',
      'Vidrarias',
      'Outros',
    ]);
    expect(workbook.getWorksheet('Químicos')?.getCell('A2').value).toBe(
      'Cloreto'
    );
    expect(workbook.getWorksheet('Vidrarias')?.getCell('A2').value).toBe(
      'Béquer'
    );
    expect(readHeaders(workbook.getWorksheet('Outros'))).toEqual(
      definitions[2][2]
    );
    expect(workbook.getWorksheet('Outros')?.getCell('A2').value).toBeNull();
  });
});

const workbookFile = (
  buffer: ArrayBuffer,
  name = 'modelo.xlsx',
  size = buffer.byteLength
) => ({
  name,
  size,
  arrayBuffer: async () => buffer,
});

describe('leitura de materiais em XLSX', () => {
  it('mantém a linha física e converte datas civis e opções para o contrato de cadastro', async () => {
    const workbook = new ExcelJS.Workbook();
    const sheet = workbook.addWorksheet('Químicos');
    sheet.addRow([...definitions[0][2]]);
    sheet.getRow(4).values = [
      'Solução de teste',
      'NaCl',
      '58,443',
      'Marca A',
      12,
      3,
      'Sala 4',
      'Sal',
      'Metro Cúbico',
      new Date('2025-12-01T00:00:00Z'),
      '04/12/2027',
    ];
    const file = workbookFile(await workbook.xlsx.writeBuffer());

    await expect(readMaterialSpreadsheet('Quimico', file)).resolves.toEqual([
      {
        linha: 4,
        produto: {
          tipo: 'Quimico',
          nomeProduto: 'Solução de teste',
          formulaQuimica: 'NaCl',
          pesoMolecular: 58.443,
          fornecedor: 'Marca A',
          quantidade: 12,
          quantidadeMinima: 3,
          localizacaoProduto: 'Sala 4',
          grupo: 'Sal',
          unidadeMedida: 'MetroCubico',
          dataFabricacao: '2025-12-01',
          dataValidade: '2027-12-04',
        },
      },
    ]);
  });

  it('rejeita o modelo de outra categoria', async () => {
    const workbook = new ExcelJS.Workbook();
    workbook.addWorksheet('Outros').addRow([...definitions[2][2]]);
    const file = workbookFile(await workbook.xlsx.writeBuffer());

    await expect(readMaterialSpreadsheet('Vidraria', file)).rejects.toThrow(
      'Vidrarias'
    );
  });

  it('ignora a aba Exemplo e rejeita abas extras fora do modelo', async () => {
    const workbook = await openWorkbook(await createMaterialTemplate('Outro'));
    const data = workbook.getWorksheet('Outros')!;
    data.getRow(4).values = [
      'Material a cadastrar',
      null,
      10,
      2,
      null,
      '15/04/2026',
      '30/09/2030',
    ];

    await expect(
      readMaterialSpreadsheet(
        'Outro',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).resolves.toEqual([
      {
        linha: 4,
        produto: {
          tipo: 'Outro',
          nomeProduto: 'Material a cadastrar',
          quantidade: 10,
          quantidadeMinima: 2,
          dataFabricacao: '2026-04-15',
          dataValidade: '2030-09-30',
        },
      },
    ]);

    workbook.addWorksheet('Rascunho').getCell('A1').value = 'Outro material';
    await expect(
      readMaterialSpreadsheet(
        'Outro',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).rejects.toThrow('aba Outros');
  });

  it('indica linha e campo de todas as células inválidas', async () => {
    const workbook = new ExcelJS.Workbook();
    const sheet = workbook.addWorksheet('Outros');
    sheet.addRow([...definitions[2][2]]);
    sheet.getRow(3).values = [
      'Fita',
      null,
      2.5,
      1,
      null,
      new Date('2025-12-01T00:00:00Z'),
      '31/02/2027',
    ];
    sheet.getRow(8).values = [
      { formula: '2+2', result: 4 },
      null,
      3,
      0,
      null,
      '2025-12-01',
      '12/12/2027',
    ];

    const file = workbookFile(await workbook.xlsx.writeBuffer());

    await expect(readMaterialSpreadsheet('Outro', file)).rejects.toMatchObject({
      issues: [
        { linha: 3, campo: 'quantidade' },
        { linha: 3, campo: 'dataValidade' },
        { linha: 8, campo: 'nomeProduto' },
      ],
    });
  });
});

const saveAs = vi.hoisted(() => vi.fn());
vi.mock('file-saver', () => ({ default: { saveAs } }));

describe('formatos e download de planilhas de materiais', () => {
  const catalog = {
    Quimico: [
      {
        nomeProduto: '=A1',
        fornecedor: '0002',
        formulaQuimica: 'CaCO₃',
        quantidade: 12,
        quantidadeMinima: 3,
        pesoMolecular: 100.087,
        unidadeMedida: 'Grama',
        dataFabricacao: '2025-12-01',
      },
    ],
    Vidraria: [
      {
        nomeProduto: 'Béquer',
        quantidade: 12,
        quantidadeMinima: 3,
        capacidade: 12.5,
        formato: 'Conica',
        graduada: false,
      },
    ],
    Outro: [],
  };

  it.each(definitions)(
    'preserva a ordem e o formato das colunas do modelo %s na exportação',
    async (category, title, headers) => {
      const model = (
        await openWorkbook(await createMaterialTemplate(category))
      ).getWorksheet(title)!;
      const exported = (
        await openWorkbook(await createMaterialExport(catalog))
      ).getWorksheet(title)!;

      expect(readHeaders(exported)).toEqual(headers);
      const columnFormats = headers.map(
        (_, index) => model.getColumn(index + 1).numFmt
      );
      expect(
        headers.map((_, index) => exported.getColumn(index + 1).numFmt)
      ).toEqual(columnFormats);

      if (category === 'Quimico') {
        expect(exported.getCell('A2').value).toBe('=A1');
        expect(exported.getCell('A2').type).toBe(ExcelJS.ValueType.String);
        expect(exported.getCell('A2').numFmt).toBe('@');
        expect(exported.getCell('C2').value).toBe(100.087);
        expect(exported.getCell('D2').value).toBe('0002');
        expect(exported.getCell('E2').value).toBe(12);
        expect(exported.getCell('E2').numFmt).toBe('0');
        expect(exported.getCell('J2').value).toEqual(
          new Date('2025-12-01T00:00:00.000Z')
        );
        expect(exported.getCell('J2').numFmt).toBe('dd/mm/yyyy');
      }
      if (category === 'Vidraria') {
        expect(exported.getCell('E2').value).toBe(12.5);
        expect(exported.getCell('G2').value).toBe('Cônica');
        expect(exported.getCell('I2').value).toBe('Não');
      }
    }
  );

  it('baixa modelo e exportação com extensão XLSX e MIME correto', async () => {
    await downloadMaterialTemplate('Vidraria');
    await downloadMaterialExport(catalog);

    expect(saveAs).toHaveBeenCalledTimes(2);
    expect(saveAs.mock.calls.map(([, name]) => name)).toEqual([
      'modelo-vidrarias.xlsx',
      'materiais.xlsx',
    ]);
    for (const [file] of saveAs.mock.calls) {
      expect(file).toBeInstanceOf(Blob);
      expect(file.size).toBeGreaterThan(0);
      expect(file.type).toBe(
        'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
      );
    }
  });

  it('traduz nomes dos campos da API para a coluna do modelo', () => {
    expect(materialFieldLabel('Vidraria', 'capacidade')).toBe(
      'Capacidade (ml)'
    );
    expect(materialFieldLabel('Quimico', 'DataValidadeConfirmada')).toBe(
      'Data de Validade'
    );
    expect(materialFieldLabel('Outro', 'QuantidadeMinima')).toBe(
      'Quantidade Mínima'
    );
    expect(materialFieldLabel('Outro', 'tipo')).toBe('tipo');
  });
});

describe('validação de modelos preenchidos', () => {
  it('aceita opções dos seletores e células vazias no modelo de vidrarias', async () => {
    const workbook = await openWorkbook(
      await createMaterialTemplate('Vidraria')
    );
    const sheet = workbook.getWorksheet('Vidrarias')!;
    sheet.getRow(2).values = [
      'Béquer',
      null,
      null,
      null,
      100,
      null,
      'Cônica',
      'Vidro Borossilicato',
      'Não',
    ];
    sheet.getRow(12).values = [
      'Proveta',
      'Marca A',
      4,
      1,
      '150,5',
      null,
      'Coluna',
      'Vidro Soda-Cal',
      true,
    ];

    expect(sheet.getCell('I2').dataValidation.formulae).toEqual(['"Sim,Não"']);
    await expect(
      readMaterialSpreadsheet(
        'Vidraria',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).resolves.toEqual([
      {
        linha: 2,
        produto: {
          tipo: 'Vidraria',
          nomeProduto: 'Béquer',
          quantidade: 0,
          quantidadeMinima: 0,
          capacidade: 100,
          formato: 'Conica',
          material: 'VidroBorossilicato',
          graduada: false,
        },
      },
      {
        linha: 12,
        produto: {
          tipo: 'Vidraria',
          nomeProduto: 'Proveta',
          quantidade: 4,
          quantidadeMinima: 1,
          fornecedor: 'Marca A',
          capacidade: 150.5,
          formato: 'Coluna',
          material: 'VidroSodaCal',
          graduada: true,
        },
      },
    ]);
  });

  it('lê datas de um modelo que usa calendário Excel de 1904', async () => {
    const workbook = await openWorkbook(await createMaterialTemplate('Outro'));
    workbook.properties.date1904 = true;
    const sheet = workbook.getWorksheet('Outros')!;
    sheet.getRow(7).values = [
      'Fita',
      '001',
      100,
      0,
      'Armário A',
      new Date('2023-05-27T00:00:00.000Z'),
      '2027-06-16',
    ];

    await expect(
      readMaterialSpreadsheet(
        'Outro',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).resolves.toEqual([
      {
        linha: 7,
        produto: {
          tipo: 'Outro',
          nomeProduto: 'Fita',
          fornecedor: '001',
          quantidade: 100,
          quantidadeMinima: 0,
          localizacaoProduto: 'Armário A',
          dataFabricacao: '2023-05-27',
          dataValidade: '2027-06-16',
        },
      },
    ]);
  });

  it('rejeita cabeçalho alterado e modelo sem linhas preenchidas', async () => {
    const bytes = await createMaterialTemplate('Quimico');
    await expect(
      readMaterialSpreadsheet('Quimico', workbookFile(bytes))
    ).rejects.toThrow('ao menos uma linha');
    const workbook = await openWorkbook(bytes);
    workbook.getWorksheet('Químicos')!.getCell('E1').value = 'Unidades';

    await expect(
      readMaterialSpreadsheet(
        'Quimico',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).rejects.toThrow('cabeçalhos');
  });

  it('rejeita extensão incompatível, arquivo grande e conteúdo corrompido', async () => {
    const bytes = new ArrayBuffer(1);
    const readFile = vi.fn().mockResolvedValue(bytes);
    await expect(
      readMaterialSpreadsheet('Outro', {
        name: 'materiais.csv',
        size: 1,
        arrayBuffer: readFile,
      })
    ).rejects.toThrow('formato .xlsx');
    await expect(
      readMaterialSpreadsheet('Outro', {
        name: 'materiais.xlsx',
        size: MATERIAL_SPREADSHEET_MAX_BYTES + 1,
        arrayBuffer: readFile,
      })
    ).rejects.toThrow('até 2 MiB');
    expect(readFile).not.toHaveBeenCalled();
    await expect(
      readMaterialSpreadsheet('Outro', workbookFile(bytes))
    ).rejects.toThrow('Não foi possível ler');
  });

  it('conta somente linhas preenchidas e recusa um lote acima do limite', async () => {
    const workbook = await openWorkbook(
      await createMaterialTemplate('Vidraria')
    );
    const sheet = workbook.getWorksheet('Vidrarias')!;
    for (let index = 0; index < MATERIAL_SPREADSHEET_MAX_ROWS; index += 1) {
      sheet.getRow(index + 3).values = ['Béquer', null, 0, 0, 100];
    }

    const rows = await readMaterialSpreadsheet(
      'Vidraria',
      workbookFile(await workbook.xlsx.writeBuffer())
    );
    expect(rows).toHaveLength(MATERIAL_SPREADSHEET_MAX_ROWS);
    expect(rows[rows.length - 1].linha).toBe(MATERIAL_SPREADSHEET_MAX_ROWS + 2);

    sheet.addRow(['Pipeta', null, 1, 0, 10]);
    await expect(
      readMaterialSpreadsheet(
        'Vidraria',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).rejects.toThrow('até 500 linhas');
  });

  it('rejeita células extras, opções desconhecidas e campos obrigatórios vazios por linha', async () => {
    const workbook = await openWorkbook(
      await createMaterialTemplate('Vidraria')
    );
    const row = workbook.getWorksheet('Vidrarias')!.getRow(2);
    row.values = [
      'Béquer',
      null,
      8,
      2,
      null,
      null,
      'Formato inexistente',
      'Quartzo',
      'Não',
      'Coluna extra',
    ];

    await expect(
      readMaterialSpreadsheet(
        'Vidraria',
        workbookFile(await workbook.xlsx.writeBuffer())
      )
    ).rejects.toMatchObject({
      issues: [
        { linha: 2, campo: 'capacidade' },
        { linha: 2, campo: 'formato' },
        { linha: 2, campo: 'J' },
      ],
    });
  });
});
