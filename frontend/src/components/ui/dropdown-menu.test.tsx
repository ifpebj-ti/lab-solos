import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuShortcut,
  DropdownMenuSub,
  DropdownMenuSubContent,
  DropdownMenuSubTrigger,
  DropdownMenuTrigger,
} from './dropdown-menu';

function MenuDeExemplo({ inset }: { inset?: boolean }) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger>Ações</DropdownMenuTrigger>
      <DropdownMenuContent>
        <DropdownMenuLabel inset={inset}>Conta</DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuGroup>
          <DropdownMenuItem inset={inset}>
            Perfil
            <DropdownMenuShortcut>⌘P</DropdownMenuShortcut>
          </DropdownMenuItem>
          <DropdownMenuCheckboxItem checked>Notificações</DropdownMenuCheckboxItem>
        </DropdownMenuGroup>
        <DropdownMenuRadioGroup value='claro'>
          <DropdownMenuRadioItem value='claro'>Tema claro</DropdownMenuRadioItem>
          <DropdownMenuRadioItem value='escuro'>Tema escuro</DropdownMenuRadioItem>
        </DropdownMenuRadioGroup>
        <DropdownMenuSub open>
          <DropdownMenuSubTrigger inset={inset}>Exportar</DropdownMenuSubTrigger>
          <DropdownMenuSubContent>
            <DropdownMenuItem>Planilha</DropdownMenuItem>
          </DropdownMenuSubContent>
        </DropdownMenuSub>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

function abrirMenu() {
  const trigger = screen.getByRole('button', { name: 'Ações' });
  trigger.focus();
  fireEvent.keyDown(trigger, { key: 'Enter' });
}

describe('DropdownMenu', () => {
  it('recua rótulo, item e submenu quando inset é informado', async () => {
    render(<MenuDeExemplo inset />);
    abrirMenu();

    const menu = await screen.findByRole('menu', { name: 'Ações' });
    expect(menu).toBeInTheDocument();
    expect(screen.getByText('Conta')).toHaveClass('pl-8');
    expect(screen.getByRole('menuitem', { name: /Perfil/ })).toHaveClass('pl-8');
    expect(screen.getByRole('menuitem', { name: 'Exportar' })).toHaveClass(
      'pl-8'
    );
    expect(screen.getByText('⌘P')).toHaveClass('ml-auto');
  });

  it('mantém o alinhamento padrão e marca as opções selecionadas', async () => {
    render(<MenuDeExemplo />);
    abrirMenu();

    await screen.findByRole('menu', { name: 'Ações' });
    expect(screen.getByText('Conta')).not.toHaveClass('pl-8');
    expect(
      screen.getByRole('menuitem', { name: /Perfil/ })
    ).not.toHaveClass('pl-8');
    expect(
      screen.getByRole('menuitem', { name: 'Exportar' })
    ).not.toHaveClass('pl-8');
    expect(
      screen.getByRole('menuitemcheckbox', { name: 'Notificações' })
    ).toHaveAttribute('aria-checked', 'true');
    expect(
      screen.getByRole('menuitemradio', { name: 'Tema claro' })
    ).toHaveAttribute('aria-checked', 'true');
    expect(
      screen.getByRole('menuitemradio', { name: 'Tema escuro' })
    ).toHaveAttribute('aria-checked', 'false');
    expect(screen.getByRole('menuitem', { name: 'Planilha' })).toBeInTheDocument();
  });
});
