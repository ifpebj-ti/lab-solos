import { afterEach, describe, expect, it, vi } from 'vitest';

import { getFieldErrorMessage, normalizeErrorField } from './errorCatalog';
import { normalizeError } from './normalizeError';

const rejeicaoLimitada = (
  retryAfter: string,
  data: Record<string, unknown> = {}
) => ({
  isAxiosError: true,
  response: { status: 429, headers: { 'Retry-After': retryAfter }, data },
});

describe('normalizeError: valores atípicos', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it.each([null, undefined, 'falha em texto', 42])(
    'classifica rejeição sem objeto como desconhecida: %s',
    (rejeicao) => {
      const erro = normalizeError(rejeicao);

      expect(erro.category).toBe('unknown');
      expect(erro).not.toHaveProperty('status');
      expect(erro).not.toHaveProperty('code');
    }
  );

  it('não usa o status do corpo quando a resposta HTTP tem status inválido', () => {
    const erro = normalizeError({
      status: 404,
      response: { status: 'erro', data: { status: 403 } },
    });

    expect(erro).not.toHaveProperty('status');
    expect(erro.category).toBe('unknown');
  });

  it('descarta Retry-After numérico acima do inteiro seguro e usa o corpo', () => {
    const erro = normalizeError(
      rejeicaoLimitada('99999999999999999999', { retryAfterSeconds: 30 })
    );

    expect(erro.category).toBe('rate_limited');
    expect(erro.retryAfterSeconds).toBe(30);
  });

  it('descarta data HTTP com formato válido mas dia inexistente', () => {
    const erro = normalizeError(rejeicaoLimitada('Mon, 99 Jan 2026 00:00:00 GMT'));

    expect(erro.category).toBe('rate_limited');
    expect(erro).not.toHaveProperty('retryAfterSeconds');
  });

  it('descarta data HTTP já passada e usa o valor do corpo', () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-10-13T12:00:00.000Z'));

    const erro = normalizeError(
      rejeicaoLimitada('Mon, 12 Oct 2026 12:00:00 GMT', { retryAfterSeconds: 5 })
    );

    expect(erro.retryAfterSeconds).toBe(5);
  });

  it('arredonda para 1 segundo o Retry-After zero', () => {
    const erro = normalizeError(rejeicaoLimitada('0'));

    expect(erro.retryAfterSeconds).toBe(1);
  });
});

describe('errorCatalog: mensagens por campo', () => {
  it('não normaliza campo que não é texto', () => {
    expect(normalizeErrorField(7)).toBeUndefined();
    expect(getFieldErrorMessage(null, 'password_too_short')).toBeUndefined();
  });

  it('associa a divergência de confirmação só ao campo de confirmação', () => {
    expect(
      getFieldErrorMessage('confirmation', 'password_confirmation_mismatch')
    ).toBe('A confirmação da senha não corresponde.');
    expect(getFieldErrorMessage('senha', 'password_confirmation_mismatch')).toBe(
      'Verifique este campo.'
    );
    expect(getFieldErrorMessage('confirmation', 'current_password_invalid')).toBe(
      'Verifique este campo.'
    );
  });

  it('usa a mensagem genérica para código conhecido que não é de senha', () => {
    expect(getFieldErrorMessage('email', 'profile_update_conflict')).toBe(
      'Verifique este campo.'
    );
  });
});
