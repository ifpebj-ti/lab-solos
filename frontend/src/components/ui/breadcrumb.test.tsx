import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import {
  Breadcrumb,
  BreadcrumbEllipsis,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from './breadcrumb';

describe('Breadcrumb', () => {
  it('monta a trilha com link, separadores e a página atual', () => {
    render(
      <Breadcrumb>
        <BreadcrumbList>
          <BreadcrumbItem>
            <BreadcrumbLink href='/admin'>Início</BreadcrumbLink>
          </BreadcrumbItem>
          <BreadcrumbSeparator data-testid='padrao' />
          <BreadcrumbItem>
            <BreadcrumbEllipsis />
          </BreadcrumbItem>
          <BreadcrumbSeparator data-testid='custom'>/</BreadcrumbSeparator>
          <BreadcrumbItem>
            <BreadcrumbPage>Materiais</BreadcrumbPage>
          </BreadcrumbItem>
        </BreadcrumbList>
      </Breadcrumb>
    );

    const nav = screen.getByRole('navigation', { name: 'breadcrumb' });
    expect(nav).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Início' })).toHaveAttribute(
      'href',
      '/admin'
    );
    expect(screen.getByText('Materiais')).toHaveAttribute(
      'aria-current',
      'page'
    );
    expect(screen.getByText('More')).toHaveClass('sr-only');

    // Sem filhos, o separador usa o chevron; com filhos, mostra o informado.
    const padrao = screen.getByTestId('padrao');
    expect(padrao.querySelector('svg')).not.toBeNull();
    expect(padrao).toHaveAttribute('aria-hidden', 'true');
    const custom = screen.getByTestId('custom');
    expect(custom.querySelector('svg')).toBeNull();
    expect(custom).toHaveTextContent('/');
  });

  it('repassa o estilo do link ao elemento filho com asChild', () => {
    render(
      <BreadcrumbLink asChild className='extra'>
        <button type='button'>Voltar à lista</button>
      </BreadcrumbLink>
    );

    const button = screen.getByRole('button', { name: 'Voltar à lista' });
    expect(button).toHaveClass('transition-colors', 'extra');
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
  });
});
