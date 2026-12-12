import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { server } from '@/test/msw/server';
import { establishTestSession } from '@/test/session';
import FormVidrarias from './FormVidraria';

const API_URL = 'http://localhost:8080/api/produtos';

const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/components/hooks/use-toast', () => ({ toast: toastMock }));

const capturarCriacao = () => {
  const corpos: unknown[] = [];
  server.use(
    http.post(API_URL, async ({ request }) => {
      corpos.push(await request.json());
      return HttpResponse.json({ id: 101 }, { status: 201 });
    })
  );
  return corpos;
};

const preencher = (rotulo: RegExp, valor: string) =>
  fireEvent.change(screen.getByLabelText(rotulo), { target: { value: valor } });

describe('FormVidrarias: valores opcionais e graduação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Element.prototype.scrollIntoView = vi.fn();
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        unobserve() {}
        disconnect() {}
      }
    );
    establishTestSession('42', 'Administrador');
  });

  it('envia vidraria graduada com material escolhido', async () => {
    const corpos = capturarCriacao();
    render(<FormVidrarias />);

    preencher(/^Nome/, 'Proveta graduada');
    preencher(/^Quantidade \(Un\)/, '4');
    preencher(/^Quantidade Mínima \(Un\)/, '1');
    preencher(/^Capacidade \(ml\)/, '100');
    const graduada = screen.getByRole('combobox', { name: 'Graduada' });
    expect(graduada).toHaveTextContent('Não');
    fireEvent.click(graduada);
    fireEvent.click(await screen.findByRole('option', { name: 'Sim' }));
    expect(graduada).toHaveTextContent('Sim');
    fireEvent.click(screen.getByRole('button', { name: 'Adicionar' }));

    await waitFor(() => expect(corpos).toHaveLength(1));
    expect(corpos[0]).toMatchObject({
      nomeProduto: 'Proveta graduada',
      quantidade: 4,
      quantidadeMinima: 1,
      capacidade: 100,
      graduada: true,
    });
    await waitFor(() =>
      expect(screen.getByRole('combobox', { name: 'Graduada' })).toHaveTextContent('Não')
    );
  });

  it('assume zero nas quantidades e omite a capacidade quando o envio ignora a validação nativa', async () => {
    const corpos = capturarCriacao();
    render(<FormVidrarias />);

    preencher(/^Nome/, 'Funil simples');
    fireEvent.submit(screen.getByRole('button', { name: 'Adicionar' }).closest('form')!);

    await waitFor(() => expect(corpos).toHaveLength(1));
    expect(corpos[0]).toMatchObject({
      nomeProduto: 'Funil simples',
      quantidade: 0,
      quantidadeMinima: 0,
    });
    expect(corpos[0]).not.toHaveProperty('capacidade');
    await waitFor(() =>
      expect(toastMock).toHaveBeenCalledWith({
        title: 'Produto criado',
        description: 'Verifique o estoque para validação...',
      })
    );
  });
});
