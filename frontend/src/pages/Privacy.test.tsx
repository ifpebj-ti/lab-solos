import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';

import Privacy from './Privacy';
import { PRIVACY_NOTICE } from './privacy/privacyNotice';

function renderPage() {
  const fetchMock = vi.fn();
  vi.stubGlobal('fetch', fetchMock);
  render(
    <MemoryRouter>
      <Privacy />
    </MemoryRouter>
  );
  return { fetchMock };
}

describe('Privacy', () => {
  it('mostra título, versão, controlador e canal de atendimento', () => {
    renderPage();

    expect(
      screen.getByRole('heading', {
        level: 1,
        name: 'Aviso de Privacidade do LabOn',
      })
    ).toBeInTheDocument();
    expect(screen.getByText(/Versão 1\.1\.0/)).toBeInTheDocument();
    expect(
      screen.getAllByText(/Instituto Federal de Pernambuco \(IFPE\)/).length
    ).toBeGreaterThan(0);
    expect(
      screen.getAllByText('controladoria@reitoria.ifpe.edu.br').length
    ).toBeGreaterThan(0);
  });

  it('informa que o aviso é mantido pela equipe e sem manifestação da Controladoria', () => {
    renderPage();

    const note = screen.getByRole('note');
    expect(note).toHaveTextContent(/mantido pela equipe do projeto LabOn/);
    expect(note).toHaveTextContent(
      /ainda não teve manifestação da Controladoria do IFPE/
    );
  });

  it('move o foco para o h1 ao montar', () => {
    renderPage();

    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });

  it('oferece sumário com uma âncora por seção', () => {
    renderPage();

    const toc = screen.getByRole('navigation', { name: 'Sumário' });
    const links = within(toc).getAllByRole('link');
    expect(links).toHaveLength(PRIVACY_NOTICE.sections.length);
    for (const section of PRIVACY_NOTICE.sections) {
      expect(
        screen.getByRole('heading', { level: 2, name: section.title })
      ).toHaveAttribute('id', section.id);
    }
  });

  it('abre o Fala.BR em nova aba com rel seguro e não faz chamadas de rede', () => {
    const { fetchMock } = renderPage();

    const links = screen
      .getAllByRole('link')
      .filter((link) => link.getAttribute('target') === '_blank');
    expect(links.length).toBeGreaterThan(0);
    for (const link of links) {
      expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    }
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('oferece link de volta ao início', () => {
    renderPage();

    expect(screen.getByRole('link', { name: /Voltar/ })).toHaveAttribute(
      'href',
      '/'
    );
  });
});
