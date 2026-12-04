import { z } from 'zod';

import { normalizeError } from '@/errors/normalizeError';
import type {
  MaterialCategory,
  MaterialImportRow,
  MaterialSpreadsheetIssue,
} from '@/features/material-spreadsheets';
import { isCivilDate } from '@/function/date';
import { api } from '@/services/BaseApi';

const successResponse = z.object({ cadastrados: z.number().int().positive() });
const invalidResponse = z.object({
  erros: z
    .array(
      z.object({
        linha: z.number().int().min(2),
        campo: z.string().min(1),
        mensagem: z.string().min(1),
      })
    )
    .nonempty(),
});
const reviewResponse = z.object({
  confirmacoes: z
    .array(
      z.object({
        linha: z.number().int().min(2),
        dataValidade: z.string().refine(isCivilDate),
      })
    )
    .nonempty(),
});

export type ExpiryConfirmation = z.infer<
  typeof reviewResponse
>['confirmacoes'][number];

type ImportResult =
  | { status: 'created'; count: number }
  | { status: 'invalid'; issues: MaterialSpreadsheetIssue[] }
  | { status: 'review'; confirmations: ExpiryConfirmation[] };

export async function importMaterialSpreadsheet(
  category: MaterialCategory,
  rows: MaterialImportRow[]
): Promise<ImportResult> {
  const response = await api.post<unknown>(
    `/Produtos/importacao/${category}`,
    { linhas: rows },
    { validateStatus: (status) => [201, 400, 409].includes(status) }
  );

  if (response.status === 201) {
    const result = successResponse.safeParse(response.data);
    if (result.success && result.data.cadastrados === rows.length) {
      return { status: 'created', count: result.data.cadastrados };
    }
    throw new Error('A resposta do cadastro em lote está inválida.');
  }

  if (response.status === 400) {
    const result = invalidResponse.safeParse(response.data);
    if (result.success) return { status: 'invalid', issues: result.data.erros };
  }

  if (response.status === 409 && category === 'Quimico') {
    const result = reviewResponse.safeParse(response.data);
    if (
      result.success &&
      result.data.confirmacoes.every(({ linha, dataValidade }) =>
        rows.some(
          (row) =>
            row.linha === linha && row.produto.dataValidade === dataValidade
        )
      )
    ) {
      return { status: 'review', confirmations: result.data.confirmacoes };
    }
  }

  throw normalizeError({ isAxiosError: true, response });
}
