import { useState } from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import {
  Sidebar,
  SidebarContent,
  SidebarGroup,
  SidebarGroupAction,
  SidebarGroupLabel,
  SidebarMenu,
  SidebarMenuAction,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarMenuSkeleton,
  SidebarMenuSub,
  SidebarMenuSubButton,
  SidebarMenuSubItem,
  SidebarProvider,
  SidebarRail,
  SidebarTrigger,
  useSidebar,
} from './sidebar';

const DESKTOP_WIDTH = 1280;
const MOBILE_WIDTH = 500;

function simularViewport(width: number) {
  vi.stubGlobal('innerWidth', width);
  vi.stubGlobal(
    'matchMedia',
    vi.fn().mockImplementation((query: string) => ({
      matches: width < 768,
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    }))
  );
}

function EstadoDaSidebar() {
  const { state, open, openMobile, isMobile } = useSidebar();
  return (
    <output data-testid='estado'>
      {JSON.stringify({ state, open, openMobile, isMobile })}
    </output>
  );
}

function estado() {
  return JSON.parse(screen.getByTestId('estado').textContent ?? '{}') as {
    state: string;
    open: boolean;
    openMobile: boolean;
    isMobile: boolean;
  };
}

function sidebarDesktop() {
  return document.querySelector('[data-variant]') as HTMLElement;
}

function SidebarDeExemplo(
  props: Omit<React.ComponentProps<typeof Sidebar>, 'children'>
) {
  return (
    <Sidebar {...props}>
      <SidebarContent>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton tooltip='Materiais'>Materiais</SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarContent>
      <SidebarRail />
    </Sidebar>
  );
}

describe('useSidebar', () => {
  it('exige um SidebarProvider', () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);

    expect(() => render(<EstadoDaSidebar />)).toThrow(
      'useSidebar must be used within a SidebarProvider.'
    );
  });
});

describe('SidebarProvider no desktop', () => {
  beforeEach(() => {
    simularViewport(DESKTOP_WIDTH);
  });

  it('recolhe e expande pelo gatilho, trocando o ícone e gravando o cookie', () => {
    const onClick = vi.fn();
    render(
      <SidebarProvider>
        <SidebarDeExemplo />
        <SidebarTrigger onClick={onClick} />
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    const trigger = document.querySelector(
      '[data-sidebar="trigger"]'
    ) as HTMLElement;
    expect(trigger).toHaveAccessibleName('Toggle Sidebar');
    expect(estado()).toMatchObject({ state: 'expanded', isMobile: false });
    expect(sidebarDesktop()).toHaveAttribute('data-collapsible', '');
    const iconeExpandida = trigger.querySelector('svg')?.innerHTML;

    fireEvent.click(trigger);

    expect(onClick).toHaveBeenCalledTimes(1);
    expect(estado()).toMatchObject({ state: 'collapsed', open: false });
    expect(sidebarDesktop()).toHaveAttribute('data-state', 'collapsed');
    expect(sidebarDesktop()).toHaveAttribute('data-collapsible', 'offcanvas');
    expect(document.cookie).toContain('sidebar_state=false');
    expect(trigger.querySelector('svg')?.innerHTML).not.toBe(iconeExpandida);

    fireEvent.click(trigger);

    expect(estado()).toMatchObject({ state: 'expanded', open: true });
    expect(document.cookie).toContain('sidebar_state=true');
  });

  it('começa recolhida com defaultOpen falso e abre pelo trilho', () => {
    render(
      <SidebarProvider defaultOpen={false}>
        <SidebarDeExemplo collapsible='icon' />
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    expect(estado().state).toBe('collapsed');
    expect(sidebarDesktop()).toHaveAttribute('data-collapsible', 'icon');

    fireEvent.click(screen.getByTitle('Toggle Sidebar'));

    expect(estado().state).toBe('expanded');
  });

  it('alterna com Ctrl+B ou Cmd+B e ignora a tecla sem modificador', () => {
    render(
      <SidebarProvider>
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    fireEvent.keyDown(window, { key: 'b' });
    expect(estado().open).toBe(true);

    fireEvent.keyDown(window, { key: 'b', ctrlKey: true });
    expect(estado().open).toBe(false);

    fireEvent.keyDown(window, { key: 'b', metaKey: true });
    expect(estado().open).toBe(true);

    fireEvent.keyDown(window, { key: 'x', ctrlKey: true });
    expect(estado().open).toBe(true);
  });

  it('aceita um valor explícito em setOpen do contexto', () => {
    function FecharSidebar() {
      const { setOpen } = useSidebar();
      return (
        <button type='button' onClick={() => setOpen(false)}>
          Fechar painel
        </button>
      );
    }

    render(
      <SidebarProvider>
        <FecharSidebar />
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Fechar painel' }));
    fireEvent.click(screen.getByRole('button', { name: 'Fechar painel' }));

    expect(estado()).toMatchObject({ state: 'collapsed', open: false });
    expect(document.cookie).toContain('sidebar_state=false');
  });

  it('delega o estado ao componente pai quando é controlada', () => {
    const onOpenChange = vi.fn();

    function SidebarControlada() {
      const [open, setOpen] = useState(true);
      return (
        <SidebarProvider
          open={open}
          onOpenChange={(value) => {
            onOpenChange(value);
            setOpen(value);
          }}
        >
          <SidebarTrigger />
          <EstadoDaSidebar />
        </SidebarProvider>
      );
    }

    render(<SidebarControlada />);
    fireEvent.click(screen.getByRole('button', { name: 'Toggle Sidebar' }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(estado().state).toBe('collapsed');
  });

  it('mantém o estado do pai quando ele ignora o pedido de mudança', () => {
    const onOpenChange = vi.fn();
    render(
      <SidebarProvider open onOpenChange={onOpenChange}>
        <SidebarTrigger />
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Toggle Sidebar' }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(estado().state).toBe('expanded');
  });

  it('aplica lado e variante flutuante ao painel do desktop', () => {
    render(
      <SidebarProvider>
        <SidebarDeExemplo side='right' variant='floating' />
      </SidebarProvider>
    );

    const sidebar = sidebarDesktop();
    expect(sidebar).toHaveAttribute('data-side', 'right');
    expect(sidebar).toHaveAttribute('data-variant', 'floating');
    const [gap, painel] = Array.from(sidebar.children) as HTMLElement[];
    expect(gap.className).toContain(
      'group-data-[collapsible=icon]:w-[calc(var(--sidebar-width-icon)+(--spacing(4)))]'
    );
    expect(painel).toHaveClass('right-0', 'p-2');
    expect(painel).not.toHaveClass('left-0');
  });

  it('aplica o recuo da variante inset e o lado esquerdo padrão', () => {
    render(
      <SidebarProvider>
        <SidebarDeExemplo variant='inset' />
      </SidebarProvider>
    );

    const [, painel] = Array.from(sidebarDesktop().children) as HTMLElement[];
    expect(painel).toHaveClass('left-0', 'p-2');
  });

  it('renderiza uma coluna fixa quando não é recolhível', () => {
    render(
      <SidebarProvider>
        <Sidebar collapsible='none' data-testid='fixa'>
          Conteúdo fixo
        </Sidebar>
      </SidebarProvider>
    );

    const fixa = screen.getByTestId('fixa');
    expect(fixa).toHaveTextContent('Conteúdo fixo');
    expect(fixa).not.toHaveAttribute('data-state');
    expect(document.querySelector('[data-variant]')).toBeNull();
  });

  it('mostra a dica do item só quando a sidebar está recolhida', async () => {
    render(
      <SidebarProvider defaultOpen={false}>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton
              tooltip={{ children: 'Empréstimos', className: 'dica' }}
            >
              Empréstimos
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarProvider>
    );

    fireEvent.focus(screen.getByRole('button', { name: 'Empréstimos' }));

    const dica = await screen.findByRole('tooltip', { name: 'Empréstimos' });
    expect(dica).toBeInTheDocument();
    expect(document.querySelector('.dica')).not.toHaveAttribute('hidden');
  });

  it('esconde a dica do item quando a sidebar está expandida', async () => {
    render(
      <SidebarProvider>
        <SidebarDeExemplo />
      </SidebarProvider>
    );

    fireEvent.focus(screen.getByRole('button', { name: 'Materiais' }));

    await waitFor(() =>
      expect(
        document.querySelector('[data-side="right"][hidden]')
      ).not.toBeNull()
    );
  });
});

describe('SidebarProvider no celular', () => {
  beforeEach(() => {
    simularViewport(MOBILE_WIDTH);
  });

  it('abre a gaveta pelo gatilho e fecha por Escape sem alterar o estado do desktop', async () => {
    render(
      <SidebarProvider>
        <SidebarDeExemplo />
        <SidebarTrigger />
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    await waitFor(() => expect(estado().isMobile).toBe(true));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Toggle Sidebar' }));

    const gaveta = await screen.findByRole('dialog', { name: 'Sidebar' });
    expect(gaveta).toHaveAttribute('data-mobile', 'true');
    expect(gaveta).toHaveTextContent('Materiais');
    expect(estado()).toMatchObject({ openMobile: true, open: true });

    fireEvent.keyDown(gaveta, { key: 'Escape' });

    await waitFor(() =>
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    );
    expect(estado()).toMatchObject({ openMobile: false, open: true });
  });

  it('esconde a dica do item no celular mesmo com a sidebar recolhida', async () => {
    render(
      <SidebarProvider defaultOpen={false}>
        <SidebarMenuButton tooltip='Perfil'>Perfil</SidebarMenuButton>
        <EstadoDaSidebar />
      </SidebarProvider>
    );

    await waitFor(() => expect(estado().isMobile).toBe(true));
    fireEvent.focus(screen.getByRole('button', { name: 'Perfil' }));

    await waitFor(() =>
      expect(
        document.querySelector('[data-side="right"][hidden]')
      ).not.toBeNull()
    );
  });
});

describe('composição dos itens da sidebar', () => {
  beforeEach(() => {
    simularViewport(DESKTOP_WIDTH);
  });

  it('renderiza rótulo e ação de grupo como o elemento filho com asChild', () => {
    render(
      <SidebarProvider>
        <SidebarGroup>
          <SidebarGroupLabel asChild>
            <h2>Cadastros</h2>
          </SidebarGroupLabel>
          <SidebarGroupAction asChild>
            <a href='/novo'>Novo cadastro</a>
          </SidebarGroupAction>
          <SidebarGroupLabel>Relatórios</SidebarGroupLabel>
          <SidebarGroupAction>Adicionar relatório</SidebarGroupAction>
        </SidebarGroup>
      </SidebarProvider>
    );

    expect(screen.getByRole('heading', { name: 'Cadastros' })).toHaveAttribute(
      'data-sidebar',
      'group-label'
    );
    expect(screen.getByRole('link', { name: 'Novo cadastro' })).toHaveAttribute(
      'data-sidebar',
      'group-action'
    );
    expect(screen.getByText('Relatórios').tagName).toBe('DIV');
    expect(
      screen.getByRole('button', { name: 'Adicionar relatório' })
    ).toHaveAttribute('data-sidebar', 'group-action');
  });

  it('marca item ativo e renderiza botões e ações de menu com asChild', () => {
    render(
      <SidebarProvider>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton asChild isActive size='lg' variant='outline'>
              <a href='/inicio'>Início</a>
            </SidebarMenuButton>
            <SidebarMenuAction showOnHover>Mais opções</SidebarMenuAction>
          </SidebarMenuItem>
          <SidebarMenuItem>
            <SidebarMenuButton size='sm'>Ajuda</SidebarMenuButton>
            <SidebarMenuAction asChild>
              <a href='/ajuda/editar'>Editar ajuda</a>
            </SidebarMenuAction>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarProvider>
    );

    const inicio = screen.getByRole('link', { name: 'Início' });
    expect(inicio).toHaveAttribute('data-active', 'true');
    expect(inicio).toHaveAttribute('data-size', 'lg');
    expect(screen.getByRole('button', { name: 'Ajuda' })).toHaveAttribute(
      'data-active',
      'false'
    );

    const maisOpcoes = screen.getByRole('button', { name: 'Mais opções' });
    expect(maisOpcoes).toHaveAttribute('data-sidebar', 'menu-action');
    expect(maisOpcoes).toHaveClass('md:opacity-0');

    const editar = screen.getByRole('link', { name: 'Editar ajuda' });
    expect(editar).toHaveAttribute('data-sidebar', 'menu-action');
    expect(editar).not.toHaveClass('md:opacity-0');
  });

  it('renderiza subitens com tamanho e estado ativo', () => {
    render(
      <SidebarProvider>
        <SidebarMenuSub>
          <SidebarMenuSubItem>
            <SidebarMenuSubButton href='/a' isActive>
              Subitem médio
            </SidebarMenuSubButton>
          </SidebarMenuSubItem>
          <SidebarMenuSubItem>
            <SidebarMenuSubButton asChild size='sm'>
              <button type='button'>Subitem pequeno</button>
            </SidebarMenuSubButton>
          </SidebarMenuSubItem>
        </SidebarMenuSub>
      </SidebarProvider>
    );

    const medio = screen.getByRole('link', { name: 'Subitem médio' });
    expect(medio).toHaveAttribute('data-size', 'md');
    expect(medio).toHaveAttribute('data-active', 'true');
    expect(medio).toHaveClass('text-sm');

    const pequeno = screen.getByRole('button', { name: 'Subitem pequeno' });
    expect(pequeno).toHaveAttribute('data-size', 'sm');
    expect(pequeno).toHaveClass('text-xs');
    expect(pequeno).not.toHaveClass('text-sm');
  });

  it('mostra o ícone do esqueleto de menu só quando pedido', () => {
    render(
      <SidebarProvider>
        <SidebarMenuSkeleton data-testid='com-icone' showIcon />
        <SidebarMenuSkeleton data-testid='sem-icone' />
      </SidebarProvider>
    );

    const comIcone = screen.getByTestId('com-icone');
    const semIcone = screen.getByTestId('sem-icone');
    expect(
      comIcone.querySelector('[data-sidebar="menu-skeleton-icon"]')
    ).not.toBeNull();
    expect(
      semIcone.querySelector('[data-sidebar="menu-skeleton-icon"]')
    ).toBeNull();

    const largura = (
      comIcone.querySelector(
        '[data-sidebar="menu-skeleton-text"]'
      ) as HTMLElement
    ).style.getPropertyValue('--skeleton-width');
    expect(Number.parseInt(largura, 10)).toBeGreaterThanOrEqual(50);
    expect(Number.parseInt(largura, 10)).toBeLessThan(90);
  });
});
