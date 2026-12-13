import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { Separator } from './separator';

describe('Separator', () => {
  it('é decorativo e horizontal por padrão', () => {
    render(<Separator data-testid='separador' />);

    const separador = screen.getByTestId('separador');
    expect(separador).toHaveAttribute('role', 'none');
    expect(separador).toHaveAttribute('data-orientation', 'horizontal');
    expect(separador).toHaveClass('h-px', 'w-full');
    expect(screen.queryByRole('separator')).not.toBeInTheDocument();
  });

  it('expõe um separador vertical semântico quando não é decorativo', () => {
    render(<Separator orientation='vertical' decorative={false} />);

    const separador = screen.getByRole('separator');
    expect(separador).toHaveAttribute('aria-orientation', 'vertical');
    expect(separador).toHaveClass('h-full', 'w-px');
    expect(separador).not.toHaveClass('h-px');
  });
});
