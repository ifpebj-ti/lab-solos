import { useState } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import SelectInput from './SelectInput';

const opcoes = [
  { value: 'Acido', label: 'Ácido' },
  { value: 'Base', label: 'Base' },
];

function SelectControlado({ error }: { error?: string }) {
  const [valor, setValor] = useState('');
  return (
    <SelectInput
      label='Grupo'
      options={opcoes}
      value={valor}
      onValueChange={setValor}
      error={error}
      required
    />
  );
}

describe('SelectInput', () => {
  beforeEach(() => {
    Element.prototype.scrollIntoView = vi.fn();
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        unobserve() {}
        disconnect() {}
      }
    );
  });

  it('associa rótulo obrigatório, escolhe uma opção e anuncia o erro', async () => {
    render(<SelectControlado error='Selecione um grupo válido' />);

    const campo = screen.getByRole('combobox', { name: 'Grupo *' });
    expect(campo).toHaveTextContent('Selecione');
    expect(campo).toHaveAttribute('aria-required', 'true');
    expect(campo).toHaveAttribute('aria-invalid', 'true');
    const alerta = screen.getByRole('alert');
    expect(alerta).toHaveTextContent('Selecione um grupo válido');
    expect(campo).toHaveAttribute('aria-describedby', alerta.id);
    expect(campo).toHaveClass('border-danger');

    fireEvent.click(campo);
    fireEvent.click(await screen.findByRole('option', { name: 'Base' }));

    expect(campo).toHaveTextContent('Base');
  });

  it('funciona sem rótulo, sem erro e como campo opcional', () => {
    render(
      <SelectInput options={opcoes} value='Acido' onValueChange={vi.fn()} />
    );

    const campo = screen.getByRole('combobox');
    expect(campo).toHaveTextContent('Ácido');
    expect(campo).not.toHaveAttribute('aria-required');
    expect(campo).not.toHaveAttribute('aria-invalid');
    expect(campo).not.toHaveAttribute('aria-describedby');
    expect(campo).toHaveClass('border-borderMy');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(document.querySelector('label')).toBeNull();
  });
});
