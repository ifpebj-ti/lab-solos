import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { createApplicationError } from '@/errors/applicationError';
import { loanFixture } from '@/test/fixtures/loan';
import { establishTestSession } from '@/test/session';

import ProfileMentee from './Profile';

const api = vi.hoisted(() => ({
  getUserById: vi.fn(),
  getLoansByUserId: vi.fn(),
  updateOwnUserProfile: vi.fn(),
}));

vi.mock('@/integration/Users', () => ({
  getUserById: api.getUserById,
  updateOwnUserProfile: api.updateOwnUserProfile,
}));
vi.mock('@/integration/Loans', () => ({
  getLoansByUserId: api.getLoansByUserId,
}));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));
vi.mock('@/components/global/ButtonLogout', () => ({ default: () => null }));

const responsavel = {
  id: 3,
  nomeCompleto: 'Grace Hopper',
  email: 'grace@example.invalid',
  telefone: '81988887777',
  dataIngresso: '2020-03-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentor',
  cidade: 'Recife',
  curso: 'Computação',
  instituicao: 'IFPE',
} as const;

const mentorado = {
  id: 7,
  nomeCompleto: 'Ada Lovelace',
  email: 'ada@example.invalid',
  telefone: null,
  dataIngresso: '2024-02-29',
  status: 'Habilitado',
  nivelUsuario: 'Mentorado',
  tipoUsuario: 'Academico',
  responsavel,
  instituicao: 'IFPE',
  cidade: 'Belo Jardim',
  curso: 'ES',
} as const;

const emprestimo = (id: number, quantidadeDeItens: number) => ({
  ...loanFixture,
  id,
  produtos: Array.from({ length: quantidadeDeItens }, (_, indice) => ({
    ...loanFixture.produtos[0],
    emprestimoId: id,
    produto: { ...loanFixture.produtos[0].produto, id: indice + 1 },
  })),
});

const serverError = (status: number) =>
  createApplicationError({
    category: 'server',
    message: 'indisponível',
    retryable: true,
    status,
  });

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/mentee/profile']}>
      <ProfileMentee />
    </MemoryRouter>
  );

const cardValue = (title: string) =>
  screen.getByText(title).closest('article') as HTMLElement;

describe('ProfileMentee: estados da consulta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    establishTestSession('7', 'Mentorado');
    api.getUserById.mockResolvedValue(mentorado);
    api.getLoansByUserId.mockResolvedValue([]);
    api.updateOwnUserProfile.mockResolvedValue(undefined);
  });

  it('exibe carregamento enquanto o perfil não responde', () => {
    api.getUserById.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByText('Carregando...')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Perfil' })).not.toBeInTheDocument();
  });

  it('mostra o responsável e soma os itens dos empréstimos da sessão', async () => {
    api.getLoansByUserId.mockResolvedValue([
      emprestimo(1, 2),
      emprestimo(2, 0),
    ]);

    renderPage();

    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();
    expect(api.getUserById).toHaveBeenCalledWith({ id: '7' });
    expect(api.getLoansByUserId).toHaveBeenCalledWith({ id: '7' });
    expect(within(cardValue('Empréstimos Realizados')).getByText('+2')).toBeInTheDocument();
    expect(within(cardValue('Itens Utilizados')).getByText('+2')).toBeInTheDocument();
    expect(screen.getByText('Nome do Responsável')).toBeInTheDocument();
    expect(screen.getByText('Grace Hopper')).toBeInTheDocument();
    expect(screen.getByText('grace@example.invalid')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('omite o bloco do responsável quando o mentorado não tem vínculo', async () => {
    api.getUserById.mockResolvedValue({ ...mentorado, responsavel: null });

    renderPage();

    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();
    expect(screen.queryByText('Nome do Responsável')).not.toBeInTheDocument();
  });


  it('não confunde falha dos empréstimos com lista vazia e recupera ao repetir', async () => {
    api.getLoansByUserId
      .mockRejectedValueOnce(serverError(503))
      .mockResolvedValueOnce([emprestimo(1, 1)]);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os empréstimos do usuário');
    expect(screen.queryByText('Ada Lovelace')).not.toBeInTheDocument();
    expect(screen.queryByText('Empréstimos Realizados')).not.toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Ada Lovelace')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(within(cardValue('Itens Utilizados')).getByText('+1')).toBeInTheDocument();
  });

  it('rejeita um perfil fora do contrato sem exibir dados parciais', async () => {
    api.getUserById.mockResolvedValue({ ...mentorado, instituicao: null });

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o usuário'
    );
    expect(screen.queryByText('Ada Lovelace')).not.toBeInTheDocument();
    expect(api.getLoansByUserId).not.toHaveBeenCalled();
  });

  it('fecha a edição dos próprios dados ao cancelar', async () => {
    renderPage();

    fireEvent.click(await screen.findByRole('button', { name: 'Editar meus dados' }));
    expect(screen.getByRole('form', { name: 'Editar meu perfil' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));

    expect(screen.queryByRole('form', { name: 'Editar meu perfil' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Editar meus dados' })).toBeInTheDocument();
  });

  it('salva o próprio telefone e reflete o valor no painel', async () => {
    renderPage();

    fireEvent.click(await screen.findByRole('button', { name: 'Editar meus dados' }));
    fireEvent.change(screen.getByLabelText('Telefone'), {
      target: { value: '81911112222' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));

    expect(await screen.findByText('Perfil atualizado.')).toBeInTheDocument();
    expect(api.updateOwnUserProfile).toHaveBeenCalledWith(
      expect.objectContaining({ userId: 7, telefone: '81911112222' })
    );
    expect(screen.getByText('81911112222', { selector: 'p' })).toBeInTheDocument();
  });
});
