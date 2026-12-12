import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { Button } from './button';

describe('Button', () => {
  it('renderiza um botão nativo por padrão', () => {
    render(<Button>Salvar</Button>);

    expect(screen.getByRole('button', { name: 'Salvar' }).tagName).toBe(
      'BUTTON'
    );
  });

  it('aplica as classes da variante ao filho quando usa asChild', () => {
    render(
      <Button asChild variant='outline' className='extra'>
        <a href='/materiais'>Ver materiais</a>
      </Button>
    );

    const link = screen.getByRole('link', { name: 'Ver materiais' });
    expect(link).toHaveAttribute('href', '/materiais');
    expect(link).toHaveClass('inline-flex', 'extra');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });
});
