import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { MaterialSpreadsheetError } from '@/features/material-spreadsheets';
import { server } from '@/test/msw/server';
import { establishTestSession } from '@/test/session';
import Register from './Register';

const API_URL = 'http://localhost:8080/api/Produtos/importacao/Quimico';
const readSpreadsheet = vi.hoisted(() => vi.fn());

vi.mock('@/features/material-spreadsheets', async (importOriginal) => ({
  ...(await importOriginal<
    typeof import('@/features/material-spreadsheets')
  >()),
  readMaterialSpreadsheet: readSpreadsheet,
}));

vi.mock('@/components/global/forms/create/FormQuimicos', () => ({
  default: () => <input aria-label='Nome manual' />,
}));
vi.mock('@/components/global/forms/create/FormVidraria', () => ({
  default: () => null,
}));
vi.mock('@/components/global/forms/create/FormOutros', () => ({
  default: () => null,
}));

const upload = new File(['planilha'], 'materiais.xlsx');
const rows = [
  {
    linha: 2,
    produto: {
      nomeProduto: 'Químico vigente',
      tipo: 'Quimico',
      quantidade: 1,
      quantidadeMinima: 0,
      dataValidade: '2099-09-09',
    },
  },
  {
    linha: 5,
    produto: {
      nomeProduto: 'Químico vencido',
      tipo: 'Quimico',
      quantidade: 1,
      quantidadeMinima: 0,
      dataValidade: '2026-09-08',
    },
  },
];

function selectSpreadsheet() {
  fireEvent.change(screen.getByLabelText('Arquivo .xlsx'), {
    target: { files: [upload] },
  });
}

describe('Importação de planilha de materiais', () => {
  beforeEach(() => {
    readSpreadsheet.mockReset();
    readSpreadsheet.mockResolvedValue(rows);
    establishTestSession('42', 'Administrador');
  });

  it('abre o seletor e envia o lote inteiro em uma requisição sem alterar o formulário individual', async () => {
    const requests: unknown[] = [];
    server.use(
      http.post(API_URL, async ({ request }) => {
        requests.push(await request.json());
        return HttpResponse.json({ cadastrados: 2 }, { status: 201 });
      })
    );
    render(<Register />);
    const manual = screen.getByLabelText('Nome manual');
    fireEvent.change(manual, { target: { value: 'Material em rascunho' } });
    const picker = vi.spyOn(screen.getByLabelText('Arquivo .xlsx'), 'click');

    fireEvent.click(screen.getByRole('button', { name: 'Importar planilha' }));
    expect(picker).toHaveBeenCalledOnce();
    selectSpreadsheet();

    expect(await screen.findByText('2 materiais cadastrados.')).toBeVisible();
    expect(readSpreadsheet).toHaveBeenCalledWith('Quimico', upload);
    expect(requests).toEqual([{ linhas: rows }]);
    expect(manual).toHaveValue('Material em rascunho');
  });

  it('explica um modelo incompatível sem enviar o lote e permite tentar novamente', async () => {
    readSpreadsheet.mockRejectedValueOnce(
      new MaterialSpreadsheetError(
        'Use um arquivo com apenas a aba Químicos, como no modelo.'
      )
    );
    const submit = vi.fn(() =>
      HttpResponse.json({ cadastrados: 2 }, { status: 201 })
    );
    server.use(http.post(API_URL, submit));
    render(<Register />);

    selectSpreadsheet();

    expect(
      await screen.findByText(
        'Use um arquivo com apenas a aba Químicos, como no modelo.'
      )
    ).toBeVisible();
    expect(submit).not.toHaveBeenCalled();
    expect(screen.getByLabelText('Arquivo .xlsx')).toHaveValue('');

    selectSpreadsheet();

    expect(await screen.findByText('2 materiais cadastrados.')).toBeVisible();
    expect(submit).toHaveBeenCalledOnce();
  });

  it('mostra o número da linha e o cabeçalho do modelo para erros da leitura e do servidor', async () => {
    readSpreadsheet.mockRejectedValueOnce(
      new MaterialSpreadsheetError('Corrija os campos da planilha.', [
        {
          linha: 4,
          campo: 'quantidade',
          mensagem: 'Informe um número inteiro.',
        },
      ])
    );
    const submit = vi.fn(() =>
      HttpResponse.json(
        {
          title: 'Corrija os dados indicados antes de importar a planilha.',
          erros: [
            {
              linha: 5,
              campo: 'nomeProduto',
              mensagem: 'Informe um nome válido.',
            },
          ],
        },
        { status: 400 }
      )
    );
    server.use(http.post(API_URL, submit));
    render(<Register />);

    selectSpreadsheet();

    expect(
      await within(await screen.findByRole('alert')).findByText(
        /Linha 4 · Quantidade — Informe um número inteiro/
      )
    ).toBeVisible();
    expect(submit).not.toHaveBeenCalled();

    selectSpreadsheet();

    expect(
      await screen.findByText(/Linha 5 · Nome — Informe um nome válido/)
    ).toBeVisible();
    expect(screen.queryByText(/Linha 4/)).not.toBeInTheDocument();
    expect(screen.queryByText(/materiais cadastrados/)).not.toBeInTheDocument();
  });

  it('reenvia todo o lote com confirmação apenas nas linhas e datas autorizadas pelo usuário', async () => {
    const requests: unknown[] = [];
    server.use(
      http.post(API_URL, async ({ request }) => {
        requests.push(await request.json());
        return requests.length === 1
          ? HttpResponse.json(
              { confirmacoes: [{ linha: 5, dataValidade: '2026-09-08' }] },
              { status: 409 }
            )
          : HttpResponse.json({ cadastrados: 2 }, { status: 201 });
      })
    );
    render(<Register />);
    selectSpreadsheet();

    const dialog = await screen.findByRole('alertdialog', {
      name: 'Confirmar químicos vencidos',
    });
    expect(within(dialog).getByText('Linha 5 · 08/09/2026')).toBeVisible();
    expect(requests).toEqual([{ linhas: rows }]);

    fireEvent.click(
      within(dialog).getByRole('button', { name: 'Confirmar e importar' })
    );

    expect(await screen.findByText('2 materiais cadastrados.')).toBeVisible();
    expect(requests).toEqual([
      { linhas: rows },
      {
        linhas: [
          rows[0],
          {
            ...rows[1],
            produto: {
              ...rows[1].produto,
              dataValidadeConfirmada: '2026-09-08',
            },
          },
        ],
      },
    ]);
  });

  it('mantém a categoria e bloqueia outro envio enquanto o lote é processado', async () => {
    let finishReading!: () => void;
    readSpreadsheet.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finishReading = () => resolve(rows);
        })
    );
    const submit = vi.fn(() =>
      HttpResponse.json({ cadastrados: 2 }, { status: 201 })
    );
    server.use(http.post(API_URL, submit));
    render(<Register />);

    selectSpreadsheet();
    expect(screen.getByRole('status')).toHaveTextContent('Importando planilha');
    expect(screen.getByRole('tab', { name: 'Vidrarias' })).toBeDisabled();
    selectSpreadsheet();
    expect(readSpreadsheet).toHaveBeenCalledOnce();
    expect(submit).not.toHaveBeenCalled();

    finishReading();

    expect(await screen.findByText('2 materiais cadastrados.')).toBeVisible();
    expect(screen.getByRole('tab', { name: 'Vidrarias' })).toBeEnabled();
    expect(submit).toHaveBeenCalledOnce();
  });

  it('exibe falha e descarta confirmação que refere uma data diferente da planilha', async () => {
    const submit = vi.fn(() =>
      HttpResponse.json(
        { confirmacoes: [{ linha: 5, dataValidade: '2026-08-08' }] },
        { status: 409 }
      )
    );
    server.use(http.post(API_URL, submit));
    render(<Register />);

    selectSpreadsheet();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível importar a planilha.'
    );
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(submit).toHaveBeenCalledOnce();
  });

  it('cancela a confirmação sem reenviar o lote', async () => {
    const submit = vi.fn(() =>
      HttpResponse.json(
        { confirmacoes: [{ linha: 5, dataValidade: '2026-09-08' }] },
        { status: 409 }
      )
    );
    server.use(http.post(API_URL, submit));
    render(<Register />);
    selectSpreadsheet();

    const dialog = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));

    await waitFor(() =>
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    );
    expect(submit).toHaveBeenCalledOnce();
    expect(
      screen.getByRole('button', { name: 'Importar planilha' })
    ).toBeEnabled();
  });
});
