import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { server } from '@/test/msw/server';
import { establishTestSession } from '@/test/session';
import FormQuimicos from './FormQuimicos';

const API_URL = 'http://localhost:8080/api/produtos';

const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/components/hooks/use-toast', () => ({ toast: toastMock }));

type SelectOption = { value: string; label: string };

vi.mock('../../inputs/SelectInput', () => ({
  default: ({
    label,
    options,
    onValueChange,
    error,
  }: {
    label: string;
    options: SelectOption[];
    onValueChange: (value: string) => void;
    error?: string;
  }) => (
    <label>
      {label}
      <select
        aria-label={label}
        defaultValue=''
        onChange={(event) => onValueChange(event.currentTarget.value)}
      >
        <option value=''>Selecione</option>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {error && <span role='alert'>{error}</span>}
    </label>
  ),
}));

vi.mock('../../inputs/PopoverInput', () => ({
  default: ({
    unidades,
    value,
    onChange,
    title = 'Medida',
  }: {
    unidades: SelectOption[];
    value: string;
    onChange: (value: string) => void;
    title?: string;
  }) => (
    <label>
      {title}
      <select
        aria-label={title}
        value={value}
        onChange={(event) => onChange(event.currentTarget.value)}
      >
        <option value=''>Selecione</option>
        {unidades.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    </label>
  ),
}));

const fillForm = () => {
  fireEvent.change(screen.getByLabelText(/^Nome/), {
    target: { value: 'Ácido de teste' },
  });
  fireEvent.change(screen.getByLabelText(/^Fórmula Química/), {
    target: { value: 'H2O' },
  });
  fireEvent.change(screen.getByLabelText(/^Quantidade(?! Mínima)/), {
    target: { value: '12' },
  });
  fireEvent.change(screen.getByLabelText(/^Quantidade Mínima/), {
    target: { value: '2' },
  });

  fireEvent.change(screen.getByLabelText('Grupo'), {
    target: { value: 'Acido' },
  });
  fireEvent.change(screen.getByLabelText('Medida'), {
    target: { value: 'Litro' },
  });
  fireEvent.change(screen.getByRole('textbox', { name: 'Data de Fabricação' }), {
    target: { value: '30/08/2026' },
  });
  fireEvent.change(screen.getByRole('textbox', { name: 'Data de Validade' }), {
    target: { value: '08/09/2026' },
  });
};

const submitForm = () =>
  fireEvent.click(screen.getByRole('button', { name: 'Adicionar' }));

const expiredProblem = (
  diaCivil = '2026-09-09',
  dataValidade = '2026-09-08'
) =>
  HttpResponse.json(
    {
      status: 409,
      title: 'Confirme o cadastro do químico vencido.',
      detail: 'Confirme a data de validade informada para continuar com o cadastro.',
      code: 'product_expiration_confirmation_required',
      correlationId: 'server-correlation-id',
      dataValidade,
      diaCivil,
    },
    { status: 409 }
  );

const toastDeFalha = async () => {
  await waitFor(() =>
    expect(toastMock).toHaveBeenLastCalledWith(
      expect.objectContaining({
        title: 'Não foi possível criar o produto',
        variant: 'destructive',
      })
    )
  );
};

const abrirRevisao = async () => {
  await fillForm();
  submitForm();
  return screen.findByRole('alertdialog', { name: 'Produto vencido' });
};

const confirmarRevisao = (dialogo: HTMLElement) =>
  fireEvent.click(
    within(dialogo).getByRole('button', { name: 'Adicionar mesmo assim' })
  );

const responderEmSequencia = (
  respostas: Array<() => Response | Promise<Response>>
) => {
  const corpos: Array<Record<string, unknown>> = [];
  server.use(
    http.post(API_URL, async ({ request }) => {
      corpos.push((await request.json()) as Record<string, unknown>);
      const responder = respostas[Math.min(corpos.length, respostas.length) - 1];
      return responder();
    })
  );
  return corpos;
};

describe('FormQuimicos: revalidação do produto vencido e fórmula', () => {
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
    window.history.replaceState({}, '', '/admin/insert');
  });

  it('só devolve o foco à fórmula quando não há trecho selecionado', () => {
    render(<FormQuimicos />);
    const formula = screen.getByLabelText<HTMLInputElement>(/^Fórmula Química/);
    fireEvent.change(formula, { target: { value: 'H2O' } });
    formula.setSelectionRange(1, 1);

    fireEvent.click(screen.getByRole('button', { name: 'Aplicar subscrito' }));

    expect(formula).toHaveValue('H2O');
    expect(formula).toHaveFocus();
  });

  it('fecha a revisão e informa a falha quando a revalidação cai', async () => {
    const corpos = responderEmSequencia([
      () => expiredProblem(),
      () => HttpResponse.json({ message: 'falha' }, { status: 500 }),
    ]);
    render(<FormQuimicos />);

    confirmarRevisao(await abrirRevisao());

    await toastDeFalha();
    await waitFor(() =>
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    );
    expect(corpos).toHaveLength(2);
    expect(corpos[1]).not.toHaveProperty('dataValidadeConfirmada');
    expect(screen.getByLabelText(/^Nome/)).toHaveValue('Ácido de teste');
  });

  it('pede revisão da validade quando o servidor passa a comparar outra data', async () => {
    const corpos = responderEmSequencia([
      () => expiredProblem(),
      () => expiredProblem('2026-09-09', '2026-09-07'),
    ]);
    render(<FormQuimicos />);

    confirmarRevisao(await abrirRevisao());

    expect(
      await screen.findByText('Revise a data de validade e envie novamente.')
    ).toBeInTheDocument();
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
    expect(corpos).toHaveLength(2);
    expect(toastMock).not.toHaveBeenCalled();
  });

  it('mantém a revisão aberta com o novo dia quando o envio confirmado ainda é recusado', async () => {
    const corpos = responderEmSequencia([
      () => expiredProblem(),
      () => expiredProblem(),
      () => expiredProblem('2026-09-11'),
    ]);
    render(<FormQuimicos />);

    const dialogo = await abrirRevisao();
    confirmarRevisao(dialogo);

    await waitFor(() => expect(corpos).toHaveLength(3));
    expect(corpos[2]).toHaveProperty('dataValidadeConfirmada', '2026-09-08');
    await waitFor(() =>
      expect(
        screen.getByRole('alertdialog', { name: 'Produto vencido' })
      ).toHaveTextContent('11/09/2026')
    );
    expect(
      screen.getByRole('button', { name: 'Adicionar mesmo assim' })
    ).toBeEnabled();
    expect(toastMock).not.toHaveBeenCalled();
  });

  it('encerra a revisão e informa a falha quando o envio confirmado traz outra validade', async () => {
    responderEmSequencia([
      () => expiredProblem(),
      () => expiredProblem(),
      () => expiredProblem('2026-09-09', '2026-09-01'),
    ]);
    render(<FormQuimicos />);

    confirmarRevisao(await abrirRevisao());

    await toastDeFalha();
    await waitFor(() =>
      expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    );
  });

  it('não fecha a revisão pelo teclado enquanto revalida', async () => {
    let liberar!: () => void;
    const portao = new Promise<void>((resolve) => {
      liberar = resolve;
    });
    responderEmSequencia([
      () => expiredProblem(),
      async () => {
        await portao;
        return HttpResponse.json({ id: 103 }, { status: 201 });
      },
    ]);
    render(<FormQuimicos />);

    const dialogo = await abrirRevisao();
    confirmarRevisao(dialogo);
    expect(
      await within(dialogo).findByRole('button', { name: 'Revalidando...' })
    ).toBeDisabled();

    fireEvent.keyDown(dialogo, { key: 'Escape' });

    expect(screen.getByRole('alertdialog', { name: 'Produto vencido' })).toBeInTheDocument();
    liberar();
    await waitFor(() =>
      expect(toastMock).toHaveBeenCalledWith({
        title: 'Produto criado',
        description: 'Verifique o estoque para validação...',
      })
    );
  });

  it('não tenta devolver o foco a um formulário que saiu da tela', async () => {
    responderEmSequencia([() => expiredProblem()]);
    const { unmount } = render(<FormQuimicos />);

    const dialogo = await abrirRevisao();
    const adicionar = screen.getByRole('button', { name: 'Adicionar', hidden: true });
    const foco = vi.spyOn(adicionar, 'focus');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Cancelar' }));
    unmount();

    await new Promise((resolve) => window.setTimeout(resolve, 10));
    expect(adicionar.isConnected).toBe(false);
    expect(foco).not.toHaveBeenCalled();
  });
});
