import { useRef, useState, type ChangeEvent } from 'react';

import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog';
import { Button } from '@/components/ui/button';
import { OPERATION_IDS } from '@/errors/errorCatalog';
import { presentError } from '@/errors/presentError';
import {
  downloadMaterialTemplate,
  materialFieldLabel,
  MaterialSpreadsheetError,
  MATERIAL_SPREADSHEET_MAX_ROWS,
  readMaterialSpreadsheet,
  type MaterialCategory,
  type MaterialImportRow,
  type MaterialSpreadsheetIssue,
} from '@/features/material-spreadsheets';
import { formatCivilDate } from '@/function/date';
import {
  importMaterialSpreadsheet,
  type ExpiryConfirmation,
} from '@/integration/MaterialSpreadsheetImport';

interface Props {
  category: MaterialCategory;
  onImportingChange: (category: MaterialCategory | null) => void;
}

type ErrorFeedback = {
  message: string;
  issues?: MaterialSpreadsheetIssue[];
};

type ExpiryReview = {
  rows: MaterialImportRow[];
  confirmations: ExpiryConfirmation[];
};

const operationMessage = {
  download: 'Preparando o modelo…',
  import: 'Importando planilha…',
};

function MaterialSpreadsheetActions({ category, onImportingChange }: Props) {
  const fileInput = useRef<HTMLInputElement>(null);
  const importButton = useRef<HTMLButtonElement>(null);
  const running = useRef(false);
  const [operation, setOperation] = useState<'download' | 'import' | null>(
    null
  );
  const [error, setError] = useState<ErrorFeedback | null>(null);
  const [result, setResult] = useState('');
  const [review, setReview] = useState<ExpiryReview | null>(null);

  async function downloadTemplate() {
    if (running.current) return;
    running.current = true;
    setOperation('download');
    setError(null);

    try {
      await downloadMaterialTemplate(category);
    } catch {
      setError({
        message: 'Não foi possível baixar o modelo. Tente novamente.',
      });
    } finally {
      running.current = false;
      setOperation(null);
    }
  }

  async function runImport(readRows: () => Promise<MaterialImportRow[]>) {
    if (running.current) return;
    running.current = true;
    setOperation('import');
    onImportingChange(category);
    setError(null);
    setResult('');
    setReview(null);

    try {
      const rows = await readRows();
      const response = await importMaterialSpreadsheet(category, rows);

      switch (response.status) {
        case 'created':
          setResult(
            response.count === 1
              ? '1 material cadastrado.'
              : `${response.count} materiais cadastrados.`
          );
          break;
        case 'invalid':
          setError({
            message: 'Corrija os dados indicados antes de importar a planilha.',
            issues: response.issues,
          });
          break;
        case 'review':
          setReview({ rows, confirmations: response.confirmations });
          break;
      }
    } catch (failure) {
      if (failure instanceof MaterialSpreadsheetError) {
        setError({ message: failure.message, issues: failure.issues });
      } else {
        const { description, suggestedAction, requestId } = presentError(
          failure,
          OPERATION_IDS.createProduct
        );
        setError({
          message: [
            'Não foi possível importar a planilha.',
            description,
            suggestedAction,
            requestId && `Código de referência ${requestId}.`,
          ]
            .filter(Boolean)
            .join(' '),
        });
      }
    } finally {
      running.current = false;
      setOperation(null);
      onImportingChange(null);
    }
  }

  function onFileSelected(event: ChangeEvent<HTMLInputElement>) {
    const file = event.currentTarget.files?.[0];
    event.currentTarget.value = '';
    if (file) void runImport(() => readMaterialSpreadsheet(category, file));
  }

  function confirmExpiry() {
    if (!review) return;
    const dates = new Map(
      review.confirmations.map(({ linha, dataValidade }) => [
        linha,
        dataValidade,
      ])
    );
    void runImport(async () =>
      review.rows.map((row) => {
        const date = dates.get(row.linha);
        return date
          ? {
              ...row,
              produto: { ...row.produto, dataValidadeConfirmada: date },
            }
          : row;
      })
    );
  }

  const status = operation ? operationMessage[operation] : result;

  return (
    <div className='mb-6 border-b border-borderMy pb-4'>
      <div className='flex flex-col gap-2 sm:flex-row sm:flex-wrap'>
        <Button
          type='button'
          variant='outline'
          aria-disabled={operation !== null}
          onClick={downloadTemplate}
        >
          Baixar planilha modelo
        </Button>
        <Button
          ref={importButton}
          type='button'
          variant='outline'
          aria-disabled={operation !== null}
          onClick={() => {
            if (!running.current) fileInput.current?.click();
          }}
        >
          Importar planilha
        </Button>
        <input
          ref={fileInput}
          type='file'
          accept='.xlsx'
          aria-label='Arquivo .xlsx'
          onChange={onFileSelected}
          hidden
        />
      </div>
      <p className='mt-2 text-sm text-clt-1'>
        Consulte a aba Exemplo do modelo e preencha a aba da categoria. Envie um
        arquivo .xlsx de até 2 MiB, com até{' '}
        {MATERIAL_SPREADSHEET_MAX_ROWS} linhas de dados.
      </p>
      <div role='status' className='text-sm font-inter-medium text-clt-2'>
        {status && <p className='mt-2'>{status}</p>}
      </div>
      {error && (
        <div
          role='alert'
          className='mt-2 rounded-md border border-danger p-3 text-sm text-clt-2'
        >
          <p className='font-inter-medium'>{error.message}</p>
          {error.issues && error.issues.length > 0 && (
            <ul className='mt-2 max-h-56 list-disc space-y-1 overflow-auto pl-5'>
              {error.issues.map(({ linha, campo, mensagem }) => (
                <li key={`${linha}-${campo}-${mensagem}`}>
                  Linha {linha} · {materialFieldLabel(category, campo)} —{' '}
                  {mensagem}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
      <AlertDialog
        open={review !== null}
        onOpenChange={(open) => {
          if (!open) setReview(null);
        }}
      >
        <AlertDialogContent
          onCloseAutoFocus={(event) => {
            event.preventDefault();
            importButton.current?.focus();
          }}
        >
          <AlertDialogHeader>
            <AlertDialogTitle>Confirmar químicos vencidos</AlertDialogTitle>
            <AlertDialogDescription>
              Verifique as datas de validade abaixo antes de confirmar a
              importação do lote.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <ul className='list-disc space-y-1 pl-5 text-sm text-clt-2'>
            {review?.confirmations.map(({ linha, dataValidade }) => (
              <li key={linha}>
                Linha {linha} · {formatCivilDate(dataValidade)}
              </li>
            ))}
          </ul>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancelar</AlertDialogCancel>
            <AlertDialogAction onClick={confirmExpiry}>
              Confirmar e importar
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}

export default MaterialSpreadsheetActions;
