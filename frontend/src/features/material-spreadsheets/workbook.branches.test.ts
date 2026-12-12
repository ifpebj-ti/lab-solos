import ExcelJS from 'exceljs';
import { describe, expect, it } from 'vitest';

import { createMaterialExport, readMaterialSpreadsheet } from '.';

const CABECALHOS_VIDRARIA = [
  'Nome',
  'Fornecedor/Marca',
  'Quantidade (Un)',
  'Quantidade Mínima (Un)',
  'Capacidade (ml)',
  'Localização',
  'Categoria',
  'Material',
  'Graduada',
];

const CABECALHOS_OUTRO = [
  'Nome',
  'Fornecedor',
  'Quantidade',
  'Quantidade Mínima',
  'Localização',
  'Data de Fabricação',
  'Data de Validade',
];

const arquivo = (buffer: ArrayBuffer) => ({
  name: 'planilha.xlsx',
  size: buffer.byteLength,
  arrayBuffer: async () => buffer,
});

async function montarPlanilha(
  aba: string,
  cabecalhos: string[],
  preencher: (sheet: ExcelJS.Worksheet) => void
) {
  const workbook = new ExcelJS.Workbook();
  const sheet = workbook.addWorksheet(aba);
  sheet.addRow(cabecalhos);
  preencher(sheet);
  return arquivo(await workbook.xlsx.writeBuffer());
}

describe('planilhas de materiais: células atípicas na importação', () => {
  it('explica número, opção e Sim/Não inválidos e células mescladas por linha', async () => {
    const file = await montarPlanilha('Vidrarias', CABECALHOS_VIDRARIA, (sheet) => {
      sheet.getRow(2).values = ['Béquer', null, null, null, 'cem', null, 7, null, 2];
      sheet.getRow(3).values = ['Proveta', null, null, null, 10, null, null, null, 'talvez'];
      sheet.getRow(4).values = ['Pipeta', 'Marca', null, null, 5];
      sheet.mergeCells('B4:C4');
    });

    const erro = await readMaterialSpreadsheet('Vidraria', file).catch(
      (error: unknown) => error
    );

    expect(erro).toMatchObject({
      name: 'MaterialSpreadsheetError',
      message: 'Corrija as linhas indicadas antes de importar a planilha.',
    });
    expect((erro as { issues: unknown[] }).issues).toEqual([
      { linha: 2, campo: 'capacidade', mensagem: 'Informe um número válido.' },
      {
        linha: 2,
        campo: 'formato',
        mensagem: 'Selecione uma das opções indicadas no modelo.',
      },
      { linha: 2, campo: 'graduada', mensagem: 'Informe Sim ou Não.' },
      { linha: 3, campo: 'graduada', mensagem: 'Informe Sim ou Não.' },
      { linha: 4, campo: 'fornecedor', mensagem: 'Informe um texto.' },
      { linha: 4, campo: 'quantidade', mensagem: 'Informe um número inteiro.' },
    ]);
  });

  it('aceita sim e nao em minúsculas e ignora linhas só com espaços', async () => {
    const file = await montarPlanilha('Vidrarias', CABECALHOS_VIDRARIA, (sheet) => {
      sheet.getRow(2).values = ['Bureta', null, 2, 1, 50, null, null, null, 'sim'];
      sheet.getRow(3).values = ['   ', null, null, null, null, null, null, null, '  '];
      sheet.getRow(4).values = ['Kitassato', null, 1, 0, 250, null, null, null, 'nao'];
    });

    await expect(readMaterialSpreadsheet('Vidraria', file)).resolves.toEqual([
      {
        linha: 2,
        produto: {
          tipo: 'Vidraria',
          nomeProduto: 'Bureta',
          quantidade: 2,
          quantidadeMinima: 1,
          capacidade: 50,
          graduada: true,
        },
      },
      {
        linha: 4,
        produto: {
          tipo: 'Vidraria',
          nomeProduto: 'Kitassato',
          quantidade: 1,
          quantidadeMinima: 0,
          capacidade: 250,
          graduada: false,
        },
      },
    ]);
  });

  it('recusa data com horário e data numérica sem formato de data', async () => {
    const file = await montarPlanilha('Outros', CABECALHOS_OUTRO, (sheet) => {
      sheet.getRow(2).values = [
        'Luvas',
        null,
        10,
        2,
        null,
        new Date('2026-04-15T10:30:00.000Z'),
        46000,
      ];
    });

    await expect(readMaterialSpreadsheet('Outro', file)).rejects.toMatchObject({
      issues: [
        {
          linha: 2,
          campo: 'dataFabricacao',
          mensagem: 'Informe uma data válida no formato dd/mm/aaaa.',
        },
        {
          linha: 2,
          campo: 'dataValidade',
          mensagem: 'Informe uma data válida no formato dd/mm/aaaa.',
        },
      ],
    });
  });
});

describe('planilhas de materiais: valores atípicos na exportação', () => {
  it('mantém opção desconhecida como texto e deixa vazia a data ausente ou inválida', async () => {
    const workbook = new ExcelJS.Workbook();
    await workbook.xlsx.load(
      await createMaterialExport({
        Quimico: [],
        Vidraria: [
          {
            nomeProduto: 'Balão',
            quantidade: 1,
            quantidadeMinima: 0,
            formato: 'Triangular',
            graduada: true,
          },
        ],
        Outro: [
          {
            nomeProduto: 'Pinça',
            quantidade: 3,
            quantidadeMinima: 1,
            dataFabricacao: '0001-01-01',
            dataValidade: '2027-02-31',
          },
        ],
      })
    );

    const vidrarias = workbook.getWorksheet('Vidrarias')!;
    expect(vidrarias.getCell('G2').value).toBe('Triangular');
    expect(vidrarias.getCell('I2').value).toBe('Sim');

    const outros = workbook.getWorksheet('Outros')!;
    expect(outros.getCell('A2').value).toBe('Pinça');
    expect(outros.getCell('F2').value).toBeNull();
    expect(outros.getCell('G2').value).toBeNull();
  });
});
