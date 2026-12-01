import { beforeEach, describe, expect, it, vi } from 'vitest';

import { clearSession, readSession, startSession } from '@/auth/session';
import {
  authenticate,
  logoutSession,
  renewSession,
  restoreSession,
} from './Auth';

const apiMocks = vi.hoisted(() => ({
  request: vi.fn(),
  get: vi.fn(),
  post: vi.fn(),
}));

vi.mock('@/services/BaseApi', () => ({
  api: Object.assign(apiMocks.request, {
    get: apiMocks.get,
    post: apiMocks.post,
  }),
}));

const validSession = {
  userId: '42',
  role: 'Mentor',
  requiresPasswordChange: false,
  csrfToken: 'proof',
};

const storedSession = () => startSession(validSession);

describe('Auth: recuperação e invalidação de sessão', () => {
  beforeEach(() => {
    clearSession({ discardAuthContext: true });
    sessionStorage.clear();
    apiMocks.request.mockReset();
    apiMocks.get.mockReset();
    apiMocks.post.mockReset();
  });

  it('não consulta o servidor quando não existe contexto local', async () => {
    await expect(restoreSession()).resolves.toBeNull();
    expect(apiMocks.get).not.toHaveBeenCalled();
  });

  it('restaura apenas a sessão confirmada pelo servidor', async () => {
    storedSession();
    apiMocks.get.mockResolvedValue({ data: validSession });

    await expect(restoreSession()).resolves.toMatchObject({
      userId: '42',
      role: 'Mentor',
    });
    expect(apiMocks.get).toHaveBeenCalledWith('Auth/session');
    expect(readSession()).toMatchObject({ userId: '42', role: 'Mentor' });
  });

  it.each([
    ['resposta incompleta', { data: { userId: '42', role: 'Mentor' } }],
    ['resposta vazia', { data: null }],
  ])('descarta o contexto ao receber %s', async (_description, response) => {
    storedSession();
    apiMocks.get.mockResolvedValue(response);

    await expect(restoreSession()).resolves.toBeNull();
    expect(readSession()).toBeNull();
    expect(sessionStorage.getItem('auth:session-context')).toBeNull();
  });

  it('descarta o contexto quando a restauração falha', async () => {
    storedSession();
    apiMocks.get.mockRejectedValue(new Error('falha de rede'));

    await expect(restoreSession()).resolves.toBeNull();
    expect(readSession()).toBeNull();
    expect(sessionStorage.getItem('auth:csrf-token')).toBeNull();
  });

  it('rejeita login quando a mudança obrigatória diverge da sessão', async () => {
    apiMocks.request.mockResolvedValue({
      data: { requiresPasswordChange: true },
    });
    apiMocks.get.mockResolvedValue({ data: validSession });
    const navigate = vi.fn();

    await expect(
      authenticate(
        {
          method: 'POST',
          params: { email: 'pessoa@example.test', password: 'segredo' },
        },
        navigate
      )
    ).rejects.toMatchObject({ name: 'ApplicationError', category: 'unknown' });
    expect(navigate).not.toHaveBeenCalled();
    expect(readSession()).toBeNull();
  });

  it('renova e valida os dados da sessão antes de retorná-la', async () => {
    apiMocks.post.mockResolvedValue({});
    apiMocks.get.mockResolvedValue({ data: validSession });

    await expect(renewSession()).resolves.toMatchObject({
      userId: '42',
      role: 'Mentor',
    });
    expect(apiMocks.post).toHaveBeenCalledWith('Auth/renew', undefined);
    expect(apiMocks.get).toHaveBeenCalledWith('Auth/session');
  });

  it('não aceita resposta inválida na renovação', async () => {
    storedSession();
    apiMocks.post.mockResolvedValue({});
    apiMocks.get.mockResolvedValue({ data: {} });

    await expect(renewSession()).rejects.toMatchObject({
      name: 'ApplicationError',
      category: 'unknown',
    });
    expect(readSession()).toBeNull();
  });

  it('descarta sessão e rota pretendida após sair com sucesso', async () => {
    storedSession();
    sessionStorage.setItem('auth:intended-route', '/mentor/');
    apiMocks.post.mockResolvedValue({});

    await logoutSession();

    expect(apiMocks.post).toHaveBeenCalledWith('Auth/logout', undefined);
    expect(readSession()).toBeNull();
    expect(sessionStorage.getItem('auth:intended-route')).toBeNull();
  });

  it('normaliza a falha de saída sem divulgar dados retornados', async () => {
    storedSession();
    apiMocks.post.mockRejectedValue({
      response: { status: 500, data: { message: 'segredo' } },
    });

    const error = await logoutSession().catch((reason: unknown) => reason);
    expect(error).toMatchObject({
      name: 'ApplicationError',
      category: 'server',
      status: 500,
    });
    expect(JSON.stringify(error)).not.toContain('segredo');
    expect(readSession()).toMatchObject({ userId: '42' });
  });
});
