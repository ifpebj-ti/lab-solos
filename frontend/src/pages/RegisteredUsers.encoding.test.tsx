import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import type { ReactElement } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import RegisteredUsers from './RegisteredUsers';

type ReportProps = {
  title: string;
  name: string;
  nivel: string;
  signer: string;
};

const usersApi = vi.hoisted(() => ({
  getRegisteredUsers: vi.fn(),
  getUserById: vi.fn(),
}));
const classApi = vi.hoisted(() => ({ getDependentesForApproval: vi.fn() }));
const saveAs = vi.hoisted(() => vi.fn());
const pdf = vi.hoisted(() =>
  vi.fn((document: ReactElement<ReportProps>) => {
    void document;
    return { toBlob: vi.fn().mockResolvedValue(new Blob(['pdf'])) };
  })
);

vi.mock('@/integration/Users', () => usersApi);
vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));
vi.mock('@/components/global/UserActionsMenu', () => ({ default: () => null }));
vi.mock('@/components/ui/popover', () => ({
  Popover: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  PopoverTrigger: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  PopoverContent: ({ children }: { children: React.ReactNode }) => <>{children}</>,
}));
vi.mock('@react-pdf/renderer', () => ({ pdf }));
vi.mock('@/components/pdf/MyDocument', () => ({ MyDocument: () => null }));
vi.mock('file-saver', () => ({ default: { saveAs }, saveAs }));

const users = [
  {
    id: 11,
    nomeCompleto: 'Ana Silva',
    email: 'ana@example.com',
    telefone: null,
    dataIngresso: '2026-09-01',
    nivelUsuario: 'Administrador',
    tipoUsuario: 'Administrador',
    status: 'Habilitado',
  },
];

function renderPage() {
  return render(
    <MemoryRouter>
      <RegisteredUsers />
    </MemoryRouter>
  );
}

async function exportReport(): Promise<ReportProps> {
  await screen.findByText('Ana Silva');
  fireEvent.click(screen.getByRole('button', { name: 'PDF' }));
  await waitFor(() =>
    expect(saveAs).toHaveBeenCalledWith(
      expect.any(Blob),
      'usuarios_cadastrados.pdf'
    )
  );

  return pdf.mock.calls[0][0].props;
}

describe('RegisteredUsers: textos sem dupla codificação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    usersApi.getRegisteredUsers.mockResolvedValue(users);
    usersApi.getUserById.mockResolvedValue({});
    classApi.getDependentesForApproval.mockResolvedValue([]);
  });

  it('mostra o título da página em português legível', async () => {
    renderPage();

    expect(
      await screen.findByRole('heading', { level: 1, name: 'Usuários Cadastrados' })
    ).toBeInTheDocument();
  });

  it('gera o relatório PDF com título legível', async () => {
    renderPage();

    const report = await exportReport();

    expect(report.title).toBe('Usuários Cadastrados');
  });

  it('usa "Não encontrado" quando faltam os dados de quem assina o relatório', async () => {
    renderPage();

    const report = await exportReport();

    expect(report.name).toBe('Não encontrado');
    expect(report.nivel).toBe('Não encontrado');
    expect(report.signer).toBe('Não encontrado');
  });
});
