import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import {
  AuthenticationWaitFeedback,
  useAuthenticationWait,
} from './AuthenticationWaitFeedback';

const MAIOR_ATRASO_DO_TIMER_MS = 2_147_483_647;

function Espera({ segundos }: { segundos: number }) {
  const espera = useAuthenticationWait();
  return (
    <div>
      <AuthenticationWaitFeedback
        isWaiting={espera.isWaiting}
        waitSeconds={espera.waitSeconds}
        isReady={espera.isReady}
      />
      <button type='button' onClick={() => espera.startWait(segundos)}>
        Iniciar espera
      </button>
      <button type='button' onClick={espera.clearWait}>
        Limpar espera
      </button>
    </div>
  );
}

describe('AuthenticationWaitFeedback: singular, estilo e esperas longas', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-10-13T15:00:00.000Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('usa o singular para espera de um segundo e aceita classe adicional', () => {
    render(
      <AuthenticationWaitFeedback
        isWaiting
        waitSeconds={1}
        isReady={false}
        className='mt-4'
      />
    );

    const status = screen.getByRole('status');
    expect(status).toHaveTextContent(/aguarde 1 segundo antes/i);
    expect(status).toHaveClass('mt-4');
  });

  it('não exibe nada sem espera em andamento nem concluída', () => {
    const { container } = render(
      <AuthenticationWaitFeedback isWaiting={false} isReady={false} />
    );

    expect(container).toBeEmptyDOMElement();
  });

  it('reagenda a espera maior que o limite do timer até o prazo real', async () => {
    const trintaDias = 30 * 24 * 60 * 60;
    render(<Espera segundos={trintaDias} />);
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar espera' }));

    const status = screen.getByRole('status');
    expect(status).toHaveTextContent(`Aguarde ${trintaDias} segundos`);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(MAIOR_ATRASO_DO_TIMER_MS);
    });
    expect(status).toHaveTextContent(`Aguarde ${trintaDias} segundos`);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(trintaDias * 1000 - MAIOR_ATRASO_DO_TIMER_MS);
    });
    expect(status).toHaveTextContent(/voc[eê] pode tentar novamente/i);

    fireEvent.click(screen.getByRole('button', { name: 'Limpar espera' }));
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });
});
