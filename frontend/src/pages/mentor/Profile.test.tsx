import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { createApplicationError } from '@/errors/applicationError';
import { loanFixture } from '@/test/fixtures/loan';
import { establishTestSession } from '@/test/session';

import ProfileMentor from './Profile';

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

const mentor = {
  id: 3,
  nomeCompleto: 'Grace Hopper',
  email: 'grace@example.invalid',
  telefone: '81988887777',
  dataIngresso: '2020-03-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentor',
  tipoUsuario: 'Academico',
  responsavel: null,
  instituicao: 'IFPE',
  cidade: 'Recife',
  curso: 'Computação',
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
    <MemoryRouter initialEntries={['/mentor/profile']}>
      <ProfileMentor />
    </MemoryRouter>
  );

const card = (title: string) =>
  screen.getByText(title).closest('article') as HTMLElement;

describe('ProfileMentor: estados da consulta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    establishTestSession('3', 'Mentor');
    api.getUserById.mockResolvedValue(mentor);
    api.getLoansByUserId.mockResolvedValue([]);
    api.updateOwnUserProfile.mockResolvedValue(undefined);
  });

  it('exibe carregamento enquanto o perfil não responde', () => {
    api.getUserById.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByText('Carregando...')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Minha Turma' })).not.toBeInTheDocument();
  });

  it('mostra os dados do mentor, o atalho da turma e os totais de empréstimos', async () => {
    api.getLoansByUserId.mockResolvedValue([
      emprestimo(1, 3),
      emprestimo(2, 0),
    ]);

    renderPage();

    expect(await screen.findByText('Grace Hopper')).toBeInTheDocument();
    expect(api.getUserById).toHaveBeenCalledWith({ id: '3' });
    expect(screen.getByRole('link', { name: 'Minha Turma' })).toHaveAttribute(
      'href',
      '/mentor/my-class'
    );
    expect(within(card('Empréstimos Realizados')).getByText('+2')).toBeInTheDocument();
    expect(within(card('Itens Utilizados')).getByText('+3')).toBeInTheDocument();
    expect(screen.getByText('81988887777')).toBeInTheDocument();
    expect(screen.queryByText('Nome do Responsável')).not.toBeInTheDocument();
  });


  it('não confunde falha dos empréstimos com lista vazia e recupera ao repetir', async () => {
    api.getLoansByUserId
      .mockRejectedValueOnce(serverError(500))
      .mockResolvedValueOnce([emprestimo(1, 1)]);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os empréstimos do usuário');
    expect(screen.queryByText('Grace Hopper')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Minha Turma' })).toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Grace Hopper')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(within(card('Itens Utilizados')).getByText('+1')).toBeInTheDocument();
  });

  it('apresenta falha do perfil sem consultar os empréstimos', async () => {
    api.getUserById.mockRejectedValue(serverError(503));

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o usuário'
    );
    expect(screen.queryByRole('button', { name: 'Editar meus dados' })).not.toBeInTheDocument();
    expect(api.getLoansByUserId).not.toHaveBeenCalled();
  });

  it('rejeita um perfil fora do contrato sem exibir dados parciais', async () => {
    api.getUserById.mockResolvedValue({ ...mentor, instituicao: null });

    renderPage();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Não foi possível carregar o usuário'
    );
    expect(screen.queryByText('Grace Hopper')).not.toBeInTheDocument();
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
      target: { value: '81933334444' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));

    expect(await screen.findByText('Perfil atualizado.')).toBeInTheDocument();
    expect(api.updateOwnUserProfile).toHaveBeenCalledWith(
      expect.objectContaining({ userId: 3, telefone: '81933334444' })
    );
    expect(screen.getByText('81933334444', { selector: 'p' })).toBeInTheDocument();
  });
});
