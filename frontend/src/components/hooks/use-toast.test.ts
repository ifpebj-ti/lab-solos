import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

type UseToastModule = typeof import('./use-toast');

// A fila de toasts é estado de módulo: cada caso importa uma instância nova
// para não herdar toasts, ids ou temporizadores de outro caso.
async function carregarModulo(): Promise<UseToastModule> {
  vi.resetModules();
  return import('./use-toast');
}

const TOAST_REMOVE_DELAY = 1000000;

describe('reducer de toasts', () => {
  let mod: UseToastModule;

  beforeEach(async () => {
    vi.useFakeTimers();
    mod = await carregarModulo();
  });

  const toastBase = (id: string, title = `Toast ${id}`) => ({
    id,
    title,
    open: true,
  });

  it('mantém apenas o toast mais recente dentro do limite', () => {
    const state = mod.reducer(
      { toasts: [toastBase('1')] },
      { type: 'ADD_TOAST', toast: toastBase('2') }
    );

    expect(mod.TOAST_LIMIT).toBe(1);
    expect(state.toasts.map((t) => t.id)).toEqual(['2']);
  });

  it('atualiza somente o toast com o mesmo id', () => {
    const state = mod.reducer(
      { toasts: [toastBase('1'), toastBase('2')] },
      { type: 'UPDATE_TOAST', toast: { id: '2', title: 'Atualizado' } }
    );

    expect(state.toasts.map((t) => t.title)).toEqual([
      'Toast 1',
      'Atualizado',
    ]);
  });

  it('fecha só o toast indicado e agenda a remoção dele', () => {
    const state = mod.reducer(
      { toasts: [toastBase('1'), toastBase('2')] },
      { type: 'DISMISS_TOAST', toastId: '1' }
    );

    expect(state.toasts.map((t) => [t.id, t.open])).toEqual([
      ['1', false],
      ['2', true],
    ]);
    expect(vi.getTimerCount()).toBe(1);
  });

  it('fecha todos os toasts quando nenhum id é informado', () => {
    const state = mod.reducer(
      { toasts: [toastBase('1'), toastBase('2')] },
      { type: 'DISMISS_TOAST' }
    );

    expect(state.toasts.every((t) => t.open === false)).toBe(true);
    expect(vi.getTimerCount()).toBe(2);
  });

  it('não agenda a remoção duas vezes para o mesmo toast', () => {
    const state = { toasts: [toastBase('1')] };
    mod.reducer(state, { type: 'DISMISS_TOAST', toastId: '1' });
    mod.reducer(state, { type: 'DISMISS_TOAST', toastId: '1' });

    expect(vi.getTimerCount()).toBe(1);
  });

  it('remove o toast indicado ou todos quando não há id', () => {
    const state = { toasts: [toastBase('1'), toastBase('2')] };

    expect(
      mod
        .reducer(state, { type: 'REMOVE_TOAST', toastId: '1' })
        .toasts.map((t) => t.id)
    ).toEqual(['2']);
    expect(mod.reducer(state, { type: 'REMOVE_TOAST' }).toasts).toEqual([]);
  });
});

describe('useToast', () => {
  let mod: UseToastModule;

  beforeEach(async () => {
    vi.useFakeTimers();
    mod = await carregarModulo();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('publica o toast aberto para os componentes inscritos', () => {
    const { result } = renderHook(() => mod.useToast());

    act(() => {
      mod.toast({ title: 'Material salvo', description: 'Registro criado.' });
    });

    expect(result.current.toasts).toHaveLength(1);
    expect(result.current.toasts[0]).toMatchObject({
      id: '1',
      title: 'Material salvo',
      description: 'Registro criado.',
      open: true,
    });
  });

  it('substitui o toast anterior pelo novo, respeitando a fila de um', () => {
    const { result } = renderHook(() => mod.useToast());

    act(() => {
      mod.toast({ title: 'Primeiro' });
      mod.toast({ title: 'Segundo' });
    });

    expect(result.current.toasts.map((t) => t.title)).toEqual(['Segundo']);
  });

  it('atualiza o conteúdo pelo controle devolvido por toast()', () => {
    const { result } = renderHook(() => mod.useToast());
    let controle!: ReturnType<UseToastModule['toast']>;

    act(() => {
      controle = mod.toast({ title: 'Enviando' });
    });
    act(() => {
      controle.update({ id: controle.id, title: 'Enviado' });
    });

    expect(result.current.toasts[0]).toMatchObject({
      id: controle.id,
      title: 'Enviado',
      open: true,
    });
  });

  it('fecha pelo controle e remove o toast após o atraso de remoção', () => {
    const { result } = renderHook(() => mod.useToast());
    let controle!: ReturnType<UseToastModule['toast']>;

    act(() => {
      controle = mod.toast({ title: 'Temporário' });
    });
    act(() => {
      controle.dismiss();
    });

    expect(result.current.toasts[0].open).toBe(false);

    act(() => {
      vi.advanceTimersByTime(TOAST_REMOVE_DELAY);
    });

    expect(result.current.toasts).toEqual([]);
  });

  it('fecha quando o componente informa onOpenChange(false) e ignora true', () => {
    const { result } = renderHook(() => mod.useToast());

    act(() => {
      mod.toast({ title: 'Controlado pelo componente' });
    });

    act(() => {
      result.current.toasts[0].onOpenChange?.(true);
    });
    expect(result.current.toasts[0].open).toBe(true);

    act(() => {
      result.current.toasts[0].onOpenChange?.(false);
    });
    expect(result.current.toasts[0].open).toBe(false);
  });

  it('fecha todos os toasts pelo dismiss do hook sem id', () => {
    const { result } = renderHook(() => mod.useToast());

    act(() => {
      mod.toast({ title: 'Aviso' });
    });
    act(() => {
      result.current.dismiss();
    });

    expect(result.current.toasts[0].open).toBe(false);
  });

  it('deixa de notificar o componente desmontado', () => {
    const primeiro = renderHook(() => mod.useToast());
    const segundo = renderHook(() => mod.useToast());

    primeiro.unmount();
    act(() => {
      mod.toast({ title: 'Somente para o inscrito' });
    });

    expect(primeiro.result.current.toasts).toEqual([]);
    expect(segundo.result.current.toasts.map((t) => t.title)).toEqual([
      'Somente para o inscrito',
    ]);
  });
});
