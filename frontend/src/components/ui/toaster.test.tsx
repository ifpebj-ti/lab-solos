import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

type ToasterModule = typeof import('./toaster');
type UseToastModule = typeof import('@/components/hooks/use-toast');
type ToastModule = typeof import('./toast');

let Toaster: ToasterModule['Toaster'];
let toast: UseToastModule['toast'];
let ToastAction: ToastModule['ToastAction'];

async function findToast(text: string) {
  const content = await screen.findByText(text, { selector: 'li *' });
  return content.closest('li') as HTMLElement;
}

describe('Toaster', () => {
  // A fila de toasts é estado de módulo; cada caso usa uma fila nova.
  beforeEach(async () => {
    vi.resetModules();
    ({ Toaster } = await import('./toaster'));
    ({ toast } = await import('@/components/hooks/use-toast'));
    ({ ToastAction } = await import('./toast'));
  });

  it('exibe título, descrição e ação do toast publicado', async () => {
    render(<Toaster />);

    act(() => {
      toast({
        title: 'Empréstimo registrado',
        description: 'O material foi reservado.',
        action: <ToastAction altText='Desfazer empréstimo'>Desfazer</ToastAction>,
      });
    });

    const status = await findToast('Empréstimo registrado');
    expect(status).toHaveTextContent('O material foi reservado.');
    expect(screen.getByRole('button', { name: 'Desfazer' })).toBeInTheDocument();
  });

  it('omite a descrição quando o toast só tem título', async () => {
    render(<Toaster />);

    act(() => {
      toast({ title: 'Somente título' });
    });

    const status = await findToast('Somente título');
    const textos = status.querySelector('.grid.gap-1') as HTMLElement;
    expect(textos.children).toHaveLength(1);
    expect(textos.firstElementChild).toHaveClass('font-inter-semibold');
  });

  it('omite o título quando o toast só tem descrição', async () => {
    render(<Toaster />);

    act(() => {
      toast({ description: 'Somente descrição' });
    });

    const status = await findToast('Somente descrição');
    const textos = status.querySelector('.grid.gap-1') as HTMLElement;
    expect(textos.children).toHaveLength(1);
    expect(textos.firstElementChild).not.toHaveClass('font-inter-semibold');
  });

  it('fecha o toast pelo botão de fechar', async () => {
    render(<Toaster />);

    act(() => {
      toast({ title: 'Fechável' });
    });

    const status = await findToast('Fechável');
    const close = status.querySelector('[toast-close]') as HTMLElement;
    expect(close).not.toBeNull();
    fireEvent.click(close);

    await waitFor(() =>
      expect(screen.queryByText('Fechável', { selector: 'li *' })).toBeNull()
    );
  });
});
