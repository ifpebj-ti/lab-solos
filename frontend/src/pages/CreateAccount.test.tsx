import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { createApplicationError } from '@/errors/applicationError';
import { createMentor } from '@/integration/Auth';
import { ThemeContext } from '@/theme/themeContext';
import CreateAccount from './CreateAccount';

vi.mock('@/integration/Auth', () => ({
  createMentor: vi.fn(),
}));

vi.mock('@/auth/session', () => ({
  clearSession: vi.fn(),
}));

vi.mock('@/components/hooks/use-toast', () => ({
  toast: vi.fn(),
}));

vi.mock('@/components/ui/checkbox', () => ({
  Checkbox: () => <input type='checkbox' />,
}));

vi.mock('@/components/ui/select', () => ({
  Select: ({
    children,
    onValueChange,
  }: {
    children: React.ReactNode;
    onValueChange: (value: string) => void;
  }) => (
    <div>
      <button type='button' onClick={() => onValueChange('mentor')}>
        Selecionar Mentor
      </button>
      <button type='button' onClick={() => onValueChange('mentorado')}>
        Selecionar Mentorado
      </button>
      <button type='button' onClick={() => onValueChange('coordenador')}>
        Selecionar papel inválido
      </button>
      {children}
    </div>
  ),
  SelectTrigger: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
  SelectValue: () => null,
  SelectContent: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
  SelectItem: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

function renderCreateAccount() {
  return render(
    <MemoryRouter>
      <CreateAccount />
      <LocationProbe />
    </MemoryRouter>
  );
}

function LocationProbe() {
  const location = useLocation();
  return <div data-testid='location'>{location.pathname}</div>;
}

function fillValidForm({
  type = 'mentor',
  responsibleEmail = '',
  cidade = '  Belo Jardim  ',
  curso = '  ES  ',
}: { type?: 'mentor' | 'mentorado'; responsibleEmail?: string; cidade?: string; curso?: string } = {}) {
  fireEvent.click(
    screen.getByRole('button', {
      name: type === 'mentor' ? /selecionar mentor$/i : /selecionar mentorado/i,
    })
  );
  const password = document.querySelector<HTMLInputElement>(
    'input[name="senha"]'
  );
  const passwordConfirmation = document.querySelector<HTMLInputElement>(
    'input[name="repeat"]'
  );

  if (!password || !passwordConfirmation) {
    throw new Error('Campos de senha não encontrados.');
  }

  fireEvent.change(screen.getByRole('textbox', { name: /nome completo/i }), {
    target: { value: 'Maria Silva' },
  });
  fireEvent.change(screen.getByRole('textbox', { name: /^email$/i }), {
    target: { value: 'maria@example.com' },
  });
  fireEvent.change(password, {
    target: { value: 'Senha123' },
  });
  fireEvent.change(passwordConfirmation, {
    target: { value: 'Senha123' },
  });
  fireEvent.change(screen.getByRole('textbox', { name: /instituição/i }), {
    target: { value: 'IFPE' },
  });
  fireEvent.change(screen.getByRole('textbox', { name: /cidade/i }), {
    target: { value: cidade },
  });
  fireEvent.change(screen.getByRole('textbox', { name: /curso/i }), {
    target: { value: curso },
  });
  fireEvent.change(screen.getByRole('textbox', { name: /telefone/i }), {
    target: { value: '81999999999' },
  });
  if (type === 'mentorado' && responsibleEmail) {
    const responsible = screen.getByRole('textbox', {
      name: /email do .*responsável/i,
    });
    fireEvent.change(responsible, { target: { value: responsibleEmail } });
  }
}

describe('CreateAccount', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre termos sem submeter cadastro válido e devolve foco ao fechar', async () => {
    renderCreateAccount();
    fillValidForm();
    const trigger = screen.getByRole('button', { name: /termos e condições/i });
    expect(trigger).toHaveAttribute('type', 'button');
    trigger.focus();
    fireEvent.click(trigger);
    expect(await screen.findByRole('dialog')).toHaveAccessibleName(
      'TERMOS E CONDIÇÕES DE USO'
    );
    fireEvent.click(screen.getByRole('button', { name: 'Fechar' }));
    await waitFor(() => expect(trigger).toHaveFocus());
    expect(createMentor).not.toHaveBeenCalled();
  });

  it('exibe um campo Cidade obrigatorio', () => {
    renderCreateAccount();

    expect(screen.getByRole('textbox', { name: /cidade/i })).toBeRequired();
  });

  it('envia cidade e curso normalizados sem fabricar sentinela', async () => {
    const legacyCitySentinel = 'Indefinido';
    vi.mocked(createMentor).mockResolvedValue({ status: 201 } as never);
    renderCreateAccount();
    fillValidForm();

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    await waitFor(() => {
      expect(createMentor).toHaveBeenCalledWith(
        expect.objectContaining({
          cidade: 'Belo Jardim',
          curso: 'ES',
        })
      );
    });
    expect(createMentor).not.toHaveBeenCalledWith(
      expect.objectContaining({ cidade: legacyCitySentinel })
    );
  });

  it('bloqueia cidade sentinela e curso fora do limite com erros de campo', async () => {
    renderCreateAccount();
    fillValidForm({ cidade: ' indefinido ', curso: 'E' });

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    expect(await screen.findByText('Informe uma cidade válida.')).toBeVisible();
    expect(
      screen.getByText('O curso deve ter entre 2 e 100 caracteres.')
    ).toBeVisible();
    expect(createMentor).not.toHaveBeenCalled();
  });

  it('associa erros do backend aos campos cidade e curso', async () => {
    const backendError = createApplicationError({
      category: 'validation',
      message: 'SENTINELA_REMOTA',
      fieldErrors: {
        cidade: ['Verifique este campo.'],
        curso: ['Verifique este campo.'],
      },
      retryable: false,
    });
    vi.mocked(createMentor).mockRejectedValue(backendError);
    renderCreateAccount();
    fillValidForm();

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    const summary = await screen.findByRole('alert', {
      name: /N.o foi poss.vel cadastrar o usu.rio/i,
    });
    expect(summary).toHaveTextContent('Verifique este campo.');
    expect(summary).not.toHaveTextContent('SENTINELA_REMOTA');

    const cityError = screen.getByText('Verifique este campo.', {
      selector: '#cidade-error',
    });
    const courseError = screen.getByText('Verifique este campo.', {
      selector: '#curso-error',
    });
    expect(screen.getByRole('textbox', { name: /cidade/i })).toHaveAttribute(
      'aria-invalid',
      'true'
    );
    expect(screen.getByRole('textbox', { name: /cidade/i })).toHaveAttribute(
      'aria-describedby',
      cityError.id
    );
    expect(screen.getByRole('textbox', { name: /curso/i })).toHaveAttribute(
      'aria-invalid',
      'true'
    );
    expect(screen.getByRole('textbox', { name: /curso/i })).toHaveAttribute(
      'aria-describedby',
      courseError.id
    );
  });

  it('mantém valores, oferece nova tentativa e reabilita o envio após falha do servidor', async () => {
    let rejectRequest: (reason: unknown) => void = () => undefined;
    const pendingRequest = new Promise<never>((_, reject) => {
      rejectRequest = reject;
    });
    vi.mocked(createMentor)
      .mockReturnValueOnce(pendingRequest as never)
      .mockResolvedValueOnce({ status: 201 } as never);
    renderCreateAccount();
    fillValidForm();

    const submitButton = screen.getByRole('button', { name: /criar conta/i });
    fireEvent.click(submitButton);
    await waitFor(() => expect(submitButton).toBeDisabled());

    rejectRequest(
      createApplicationError({
        category: 'server',
        message: 'SENTINELA_TOKEN_SENHA_STACK',
        retryable: true,
      })
    );

    const summary = await screen.findByRole('alert', {
      name: /N.o foi poss.vel cadastrar o usu.rio/i,
    });
    expect(summary).toHaveTextContent('Tentar novamente mais tarde.');
    expect(summary).not.toHaveTextContent('SENTINELA_TOKEN_SENHA_STACK');
    expect(submitButton).toBeEnabled();
    expect(screen.getByRole('textbox', { name: /cidade/i })).toHaveValue(
      '  Belo Jardim  '
    );

    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    await waitFor(() => expect(createMentor).toHaveBeenCalledTimes(2));
  });

  it('bloqueia confirmação de senha divergente sem criar conta', async () => {
    renderCreateAccount();
    fillValidForm();

    const confirmation = document.querySelector<HTMLInputElement>(
      'input[name="repeat"]'
    );
    if (!confirmation) throw new Error('Campo de confirmação não encontrado.');

    fireEvent.change(confirmation, { target: { value: 'Senha456' } });
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    expect(await screen.findByText(/As senhas n.o coincidem/i)).toBeVisible();
    expect(createMentor).not.toHaveBeenCalled();
  });

  it('não associa campos remotos desconhecidos nem mensagens vazias a campos do cadastro', async () => {
    vi.mocked(createMentor).mockRejectedValue(
      createApplicationError({
        category: 'validation',
        message: 'SENTINELA_REMOTA',
        fieldErrors: {
          campoInterno: ['Não deve aparecer no cadastro.'],
          email: [],
        },
        retryable: false,
      })
    );
    renderCreateAccount();
    fillValidForm();

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    const summary = await screen.findByRole('alert', {
      name: /N.o foi poss.vel cadastrar o usu.rio/i,
    });
    expect(summary).not.toHaveTextContent('SENTINELA_REMOTA');
    expect(screen.getByRole('textbox', { name: /^email$/i })).not.toHaveAttribute(
      'aria-invalid',
      'true'
    );
  });

  it('ignora um papel que não faz parte das opções de cadastro', () => {
    renderCreateAccount();

    fireEvent.click(screen.getByRole('button', { name: 'Selecionar papel inválido' }));

    expect(
      screen.queryByRole('textbox', { name: /email do responsável/i })
    ).not.toBeInTheDocument();
    expect(createMentor).not.toHaveBeenCalled();
  });

  it('conclui o fluxo quando a integração responde sem o status de criação', async () => {
    vi.mocked(createMentor).mockResolvedValue({ status: 202 } as never);
    renderCreateAccount();
    fillValidForm();

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent('/'));
    expect(createMentor).toHaveBeenCalledOnce();
  });

  it('preserva um erro específico de responsável enviado pelo servidor', async () => {
    vi.mocked(createMentor).mockRejectedValueOnce(
      createApplicationError({
        category: 'validation',
        code: 'registration_responsible_invalid',
        message: 'Os dados informados precisam de revisão.',
        fieldErrors: { emailMentor: ['O vínculo informado precisa ser revisado.'] },
        retryable: false,
      })
    );
    renderCreateAccount();
    fillValidForm({ type: 'mentorado', responsibleEmail: 'mentor@example.org' });

    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    expect(
      await screen.findByText('O vínculo informado precisa ser revisado.', {
        selector: '#emailMentor-error',
      })
    ).toBeVisible();
  });

  it('mostra o controle de tema quando o contexto do aplicativo está disponível', () => {
    render(
      <ThemeContext.Provider
        value={{ theme: 'light', setTheme: vi.fn(), toggleTheme: vi.fn() }}
      >
        <MemoryRouter>
          <CreateAccount />
        </MemoryRouter>
      </ThemeContext.Provider>
    );

    expect(screen.getByRole('button', { name: 'Mudar para tema escuro' })).toBeInTheDocument();
  });

  it('não solicita responsável para Mentor e envia o papel escolhido', async () => {
    vi.mocked(createMentor).mockResolvedValue({ status: 201 } as never);
    renderCreateAccount();
    fillValidForm();

    expect(
      screen.queryByRole('textbox', { name: /email do responsável/i })
    ).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    await waitFor(() => {
      expect(createMentor).toHaveBeenCalledWith(
        expect.objectContaining({
          nivelUsuario: 'Mentor',
          responsavelEmail: '',
          tipoUsuario: 'Academico',
        })
      );
    });
  });

  it('exige responsável para Mentorado e envia a modalidade selecionada', async () => {
    vi.mocked(createMentor).mockResolvedValue({ status: 201 } as never);
    renderCreateAccount();
    fillValidForm({ type: 'mentorado' });

    const responsible = screen.getByRole('textbox', {
      name: /email do .*responsável/i,
    });
    expect(responsible).toBeRequired();
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));
    expect(await screen.findByText('Informe o e-mail do responsável.')).toBeVisible();
    expect(createMentor).not.toHaveBeenCalled();

    fireEvent.change(responsible, { target: { value: 'mentor@example.com' } });
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));
    await waitFor(() => {
      expect(createMentor).toHaveBeenCalledWith(
        expect.objectContaining({
          nivelUsuario: 'Mentorado',
          responsavelEmail: 'mentor@example.com',
        })
      );
    });
  });

  it('associa vínculo inválido ao responsável e uniformiza conflito de cadastro', async () => {
    const responsibleError = createApplicationError({
      category: 'validation',
      status: 400,
      code: 'registration_responsible_invalid',
      message: 'Os dados informados precisam de revisão.',
      retryable: false,
    });
    vi.mocked(createMentor).mockRejectedValueOnce(responsibleError);
    renderCreateAccount();
    fillValidForm({ type: 'mentorado', responsibleEmail: 'nao-existe@example.com' });
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    const responsible = screen.getByRole('textbox', {
      name: /email do .*responsável/i,
    });
    const fieldError = await screen.findByText(
      'Verifique o e-mail do responsável informado.',
      { selector: '#emailMentor-error' }
    );
    expect(fieldError).toBeVisible();
    expect(
      screen.getByRole('alert', {
        name: /N.o foi poss.vel cadastrar o usu.rio/i,
      })
    ).toHaveTextContent('Verifique o e-mail do responsável informado.');
    expect(responsible).toHaveAttribute('aria-invalid', 'true');

    vi.mocked(createMentor).mockRejectedValueOnce(
      createApplicationError({
        category: 'conflict',
        status: 409,
        code: 'registration_conflict',
        message: 'O conteúdo foi alterado ou já processado.',
        retryable: false,
      })
    );
    fireEvent.change(responsible, { target: { value: 'responsavel@example.com' } });
    fireEvent.click(screen.getByRole('button', { name: /criar conta/i }));

    expect(
      await screen.findByText(
        'Não foi possível concluir o cadastro com os dados informados.'
      )
    ).toBeVisible();
  });

  it('liga o aviso de privacidade em nova aba, junto ao aceite e nos termos', async () => {
    renderCreateAccount();

    const expectSafeNewTabLink = (link: HTMLElement) => {
      expect(link).toHaveAttribute('href', '/privacidade');
      expect(link).toHaveAttribute('target', '_blank');
      expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    };

    expectSafeNewTabLink(
      screen.getByRole('link', {
        name: 'Aviso de privacidade (abre em nova aba)',
      })
    );

    fireEvent.click(screen.getByRole('button', { name: /termos e condições/i }));
    const dialog = await screen.findByRole('dialog');

    expectSafeNewTabLink(
      within(dialog).getByRole('link', {
        name: 'Aviso de privacidade (abre em nova aba)',
      })
    );
    expect(dialog).not.toHaveTextContent('[Política de Privacidade]');
    expect(dialog).not.toHaveTextContent('@discente');
    expect(dialog).toHaveTextContent('controladoria@reitoria.ifpe.edu.br');
    expect(dialog).toHaveTextContent('Dados Pessoais – LGPD');
  });
});
