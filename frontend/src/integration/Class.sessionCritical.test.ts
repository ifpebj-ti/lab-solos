import { afterEach, describe, expect, it, vi } from 'vitest';

import { clearSession } from '@/auth/session';
import {
  approveDependente,
  getDependentes,
  getLoansByDependentes,
  rejectDependente,
} from './Class';

const api = vi.hoisted(() => vi.fn());
vi.mock('@/services/BaseApi', () => ({ api }));

describe('Class: operações sem sessão', () => {
  afterEach(() => {
    api.mockReset();
    clearSession({ discardAuthContext: true });
  });

  it.each([
    ['consulta de dependentes', () => getDependentes()],
    ['consulta de empréstimos', () => getLoansByDependentes()],
    ['aprovação', () => approveDependente(7)],
    ['rejeição', () => rejectDependente(7)],
  ])('impede %s sem enviar requisição sem sessão', async (_name, operation) => {
    clearSession({ discardAuthContext: true });

    await expect(operation()).rejects.toMatchObject({
      name: 'ApplicationError',
      category: 'unknown',
    });
    expect(api).not.toHaveBeenCalled();
  });
});
