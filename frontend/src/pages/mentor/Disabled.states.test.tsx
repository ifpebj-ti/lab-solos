import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import Disabled from './Disabled';

const classApi = vi.hoisted(() => ({ getDependentes: vi.fn() }));

vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/mentor/my-class/disabled']}>
      <Disabled />
    </MemoryRouter>
  );

describe('Disabled: carregamento e falha da consulta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    classApi.getDependentes.mockResolvedValue([]);
  });

  it('expõe o carregamento enquanto a consulta não responde', () => {
    classApi.getDependentes.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
  });

  it('apresenta falha sem confundir com lista vazia e recupera ao repetir', async () => {
    classApi.getDependentes.mockRejectedValueOnce({ response: { status: 503 } });

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os dependentes');
    expect(screen.queryByText('Nenhum dado disponível para exibição.')).not.toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Nenhum dado disponível para exibição.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(classApi.getDependentes).toHaveBeenCalledTimes(2);
  });

  it('registra a falha no console de depuração apenas em desenvolvimento', async () => {
    const debug = vi.spyOn(console, 'debug').mockImplementation(() => {});
    const falha = { response: { status: 503 } };
    classApi.getDependentes.mockRejectedValue(falha);

    const primeiro = renderPage();
    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(debug).not.toHaveBeenCalled();
    primeiro.unmount();

    vi.stubEnv('NODE_ENV', 'development');
    try {
      renderPage();
      expect(await screen.findByRole('alert')).toBeInTheDocument();
      expect(debug).toHaveBeenCalledWith('Erro ao buscar dados de empréstimos:', falha);
    } finally {
      vi.unstubAllEnvs();
    }
  });
});
