import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import Register from '@/pages/insert/Register';

const downloadTemplate = vi.hoisted(() => vi.fn().mockResolvedValue(undefined));

vi.mock('@/features/material-spreadsheets', async (importOriginal) => ({
  ...(await importOriginal<
    typeof import('@/features/material-spreadsheets')
  >()),
  downloadMaterialTemplate: downloadTemplate,
}));

vi.mock('@/components/global/forms/create/FormQuimicos', () => ({
  default: () => (
    <div data-testid='manual-form-quimicos'>Formulário de químicos</div>
  ),
}));

vi.mock('@/components/global/forms/create/FormVidraria', () => ({
  default: () => (
    <div data-testid='manual-form-vidrarias'>Formulário de vidrarias</div>
  ),
}));

vi.mock('@/components/global/forms/create/FormOutros', () => ({
  default: () => (
    <div data-testid='manual-form-outros'>Formulário de outros</div>
  ),
}));

describe('Register', () => {
  it.each([
    ['Químicos', 'manual-form-quimicos', 'Quimico'],
    ['Vidrarias', 'manual-form-vidrarias', 'Vidraria'],
    ['Outros', 'manual-form-outros', 'Outro'],
  ])(
    'oferece o modelo e mantém o formulário na aba %s',
    async (tabName, formTestId, type) => {
      render(<Register />);

      expect(
        screen.getByRole('heading', { name: 'Adicionar Bens' })
      ).toBeInTheDocument();
      fireEvent.mouseDown(screen.getByRole('tab', { name: tabName }));

      const panel = within(screen.getByRole('tabpanel'));
      expect(panel.getByTestId(formTestId)).toBeVisible();
      expect(
        panel.getByRole('button', { name: 'Importar planilha' })
      ).toBeVisible();

      downloadTemplate.mockClear();
      fireEvent.click(
        panel.getByRole('button', { name: 'Baixar planilha modelo' })
      );
      await waitFor(() => expect(downloadTemplate).toHaveBeenCalledOnce());
      expect(downloadTemplate).toHaveBeenCalledWith(type);
    }
  );
});
