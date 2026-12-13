import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { OPERATION_IDS } from '@/errors/errorCatalog';
import UserStatusManager from './UserStatusManager';

const usersApi = vi.hoisted(() => ({
  getCurrentUser: vi.fn(),
  updateUserStatus: vi.fn(),
}));
const notifyErrorMock = vi.hoisted(() => vi.fn());

vi.mock('@/integration/Users', () => usersApi);
vi.mock('@/errors/presentError', () => ({ notifyError: notifyErrorMock }));

const ADMIN_ID = 1;
const ALVO_ID = 9;

const renderizar = (
  props: Partial<Parameters<typeof UserStatusManager>[0]> = {}
) =>
  render(
    <UserStatusManager
      userId={ALVO_ID}
      currentStatus='Habilitado'
      userName='Ana Souza'
      {...props}
    />
  );

const seletor = (nome = 'Ana Souza') =>
  screen.getByRole('combobox', { name: `Status de ${nome}` });

const escolher = async (rotulo: string, nome?: string) => {
  fireEvent.click(seletor(nome));
  fireEvent.click(await screen.findByRole('option', { name: rotulo }));
};

describe('UserStatusManager', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    usersApi.getCurrentUser.mockResolvedValue({ id: ADMIN_ID });
    usersApi.updateUserStatus.mockResolvedValue({});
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

  it('mostra o próprio usuário sem controle de status', async () => {
    usersApi.getCurrentUser.mockResolvedValue({ id: ALVO_ID });
    renderizar({ currentStatus: 'Desabilitado' });

    expect(await screen.findByText('Seu usuário')).toBeInTheDocument();
    expect(screen.getByText('Desabilitado')).toBeInTheDocument();
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
  });

  it('pede confirmação, desabilita o usuário e avisa o pai', async () => {
    const onStatusUpdate = vi.fn();
    renderizar({ onStatusUpdate });
    await waitFor(() => expect(usersApi.getCurrentUser).toHaveBeenCalledOnce());

    await escolher('Desabilitado');

    const dialogo = await screen.findByRole('alertdialog', {
      name: 'Alterar status do usuário',
    });
    expect(dialogo).toHaveTextContent('Ana Souza');
    expect(dialogo).toHaveTextContent('Status atualHabilitado');
    expect(dialogo).toHaveTextContent('Novo statusDesabilitado');
    fireEvent.click(screen.getByRole('button', { name: 'Desabilitar' }));

    await waitFor(() => expect(onStatusUpdate).toHaveBeenCalledWith('Desabilitado'));
    expect(usersApi.updateUserStatus).toHaveBeenCalledExactlyOnceWith({
      userId: ALVO_ID,
      status: 'Desabilitado',
    });
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    await waitFor(() => expect(seletor()).toHaveTextContent('Desabilitado'));
    expect(seletor()).toBeEnabled();
  });

  it('comportamento atual: sem o pai sincronizar currentStatus, voltar ao status original não pede confirmação nem chama a API', async () => {
    renderizar();
    await escolher('Desabilitado');
    fireEvent.click(await screen.findByRole('button', { name: 'Desabilitar' }));
    await waitFor(() => expect(seletor()).toHaveTextContent('Desabilitado'));

    await escolher('Habilitado');

    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(usersApi.updateUserStatus).toHaveBeenCalledTimes(1);
  });

  it('habilita um usuário desabilitado com a ação positiva', async () => {
    renderizar({ currentStatus: 'Desabilitado' });

    await escolher('Habilitado');

    expect(await screen.findByRole('alertdialog')).toHaveTextContent(
      'Você está prestes a Habilitar o usuário:'
    );
    fireEvent.click(screen.getByRole('button', { name: 'Habilitar' }));
    await waitFor(() =>
      expect(usersApi.updateUserStatus).toHaveBeenCalledWith({
        userId: ALVO_ID,
        status: 'Habilitado',
      })
    );
  });

  it('restaura o status e notifica o erro quando a atualização falha', async () => {
    const falha = new Error('falha remota');
    usersApi.updateUserStatus.mockRejectedValue(falha);
    const onStatusUpdate = vi.fn();
    renderizar({ onStatusUpdate });

    await escolher('Desabilitado');
    fireEvent.click(await screen.findByRole('button', { name: 'Desabilitar' }));

    await waitFor(() =>
      expect(notifyErrorMock).toHaveBeenCalledWith(
        falha,
        OPERATION_IDS.updateUserStatus
      )
    );
    expect(onStatusUpdate).not.toHaveBeenCalled();
    await waitFor(() => expect(seletor()).toHaveTextContent('Habilitado'));
    expect(seletor()).toBeEnabled();
  });

  it('cancela a confirmação sem chamar a API', async () => {
    renderizar();

    await escolher('Desabilitado');
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar' }));

    await waitFor(() =>
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    );
    expect(usersApi.updateUserStatus).not.toHaveBeenCalled();
    expect(seletor()).toHaveTextContent('Habilitado');
  });

  it('continua utilizável quando a sessão atual não é carregada e segue o status do pai', async () => {
    usersApi.getCurrentUser.mockRejectedValue(new Error('sem sessão'));
    const { rerender } = render(
      <UserStatusManager userId={ALVO_ID} currentStatus='Habilitado' />
    );

    await waitFor(() => expect(usersApi.getCurrentUser).toHaveBeenCalledOnce());
    expect(seletor('Usuario')).toHaveTextContent('Habilitado');

    rerender(<UserStatusManager userId={ALVO_ID} currentStatus='Desabilitado' />);

    expect(seletor('Usuario')).toHaveTextContent('Desabilitado');
  });
});
