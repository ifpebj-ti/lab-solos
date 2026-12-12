import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { updateOwnUserProfile } from '@/integration/Users';
import ProfileContactForm from './ProfileContactForm';

vi.mock('@/integration/Users', () => ({
  updateOwnUserProfile: vi.fn(),
}));

const usuario = {
  id: 7,
  nomeCompleto: 'Ada Lovelace',
  email: 'ada@example.com',
  telefone: '555-0100',
};

const erroHttp = (status: number) => ({
  isAxiosError: true,
  response: { status, data: { message: 'RESPOSTA_REMOTA' } },
});

const renderizar = () => {
  const onSaved = vi.fn();
  const onCancel = vi.fn();
  render(
    <ProfileContactForm user={usuario} onSaved={onSaved} onCancel={onCancel} />
  );
  return { onSaved, onCancel };
};

const alterarNomeESalvar = () => {
  fireEvent.change(screen.getByLabelText('Nome completo'), {
    target: { value: 'Ada King' },
  });
  fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
};

describe('ProfileContactForm: respostas e estados adicionais', () => {
  beforeEach(() => {
    vi.mocked(updateOwnUserProfile).mockReset();
    vi.mocked(updateOwnUserProfile).mockResolvedValue(undefined);
  });

  it.each([
    [404, 'Este perfil não está mais disponível. Nenhum dado foi alterado.'],
    [400, 'Não foi possível atualizar o perfil. Revise os dados e tente novamente.'],
    [500, 'Não foi possível atualizar o perfil. Tente novamente.'],
  ])('explica a falha HTTP %s sem expor a resposta remota', async (status, mensagem) => {
    vi.mocked(updateOwnUserProfile).mockRejectedValue(erroHttp(status));
    const { onSaved } = renderizar();

    alterarNomeESalvar();

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent(mensagem);
    expect(alerta).not.toHaveTextContent('RESPOSTA_REMOTA');
    expect(onSaved).not.toHaveBeenCalled();
    expect(screen.getByLabelText('Nome completo')).toHaveValue('Ada King');
    expect(screen.getByRole('button', { name: 'Salvar alterações' })).toBeEnabled();
  });

  it('salva só o nome, remove o telefone vazio e confirma sem pedir senha', async () => {
    const { onSaved } = renderizar();

    fireEvent.change(screen.getByLabelText('Telefone'), { target: { value: '' } });
    alterarNomeESalvar();

    expect(await screen.findByRole('status')).toHaveTextContent('Perfil atualizado.');
    expect(updateOwnUserProfile).toHaveBeenCalledWith({
      userId: 7,
      currentName: 'Ada Lovelace',
      currentEmail: 'ada@example.com',
      currentPhone: '555-0100',
      nomeCompleto: 'Ada King',
      email: 'ada@example.com',
      telefone: null,
    });
    expect(onSaved).toHaveBeenCalledWith({
      nomeCompleto: 'Ada King',
      email: 'ada@example.com',
      telefone: null,
    });
  });

  it('oculta e limpa a senha ao voltar o e-mail para o endereço vigente', () => {
    renderizar();
    const email = screen.getByLabelText('E-mail');

    fireEvent.change(email, { target: { value: 'ada.nova@example.com' } });
    fireEvent.change(screen.getByLabelText('Senha atual'), {
      target: { value: 'segredo-temporario' },
    });
    fireEvent.change(email, { target: { value: 'ada@example.com' } });

    expect(screen.queryByLabelText('Senha atual')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Salvar alterações' })).toBeDisabled();

    fireEvent.change(email, { target: { value: 'ada.nova@example.com' } });
    expect(screen.getByLabelText('Senha atual')).toHaveValue('');
  });

  it('ignora o envio do formulário sem alterações', () => {
    renderizar();

    fireEvent.submit(screen.getByRole('form', { name: 'Editar meu perfil' }));

    expect(updateOwnUserProfile).not.toHaveBeenCalled();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('ignora novo envio enquanto o primeiro ainda está pendente', async () => {
    let liberar!: () => void;
    vi.mocked(updateOwnUserProfile).mockImplementation(
      () => new Promise<void>((resolve) => { liberar = resolve; })
    );
    renderizar();

    alterarNomeESalvar();
    expect(await screen.findByRole('button', { name: 'Salvando...' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Cancelar' })).toBeDisabled();
    fireEvent.submit(screen.getByRole('form', { name: 'Editar meu perfil' }));

    expect(updateOwnUserProfile).toHaveBeenCalledTimes(1);
    liberar();
    expect(await screen.findByRole('status')).toHaveTextContent('Perfil atualizado.');
  });
});
