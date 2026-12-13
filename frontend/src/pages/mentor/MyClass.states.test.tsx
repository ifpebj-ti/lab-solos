import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import MyClass from './MyClass';

const classApi = vi.hoisted(() => ({ getDependentes: vi.fn() }));

vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const dependente = (id: number, nomeCompleto: string, status = 'Habilitado') => ({
  id,
  nomeCompleto,
  email: `${id}@example.invalid`,
  telefone: null,
  dataIngresso: '2026-09-01',
  status,
  nivelUsuario: 'Mentorado',
  cidade: 'Belo Jardim',
  curso: 'ES',
  instituicao: 'IFPE',
});

const renderPage = () =>
  render(
    <MemoryRouter initialEntries={['/mentor/my-class']}>
      <MyClass />
    </MemoryRouter>
  );

const names = () =>
  within(screen.getByRole('list', { name: 'Minha turma' }))
    .getAllByRole('listitem')
    .map((item) => item.textContent?.match(/Mentorado [A-Z]/)?.[0]);

describe('MyClass: carregamento, erro e ordem da turma', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    classApi.getDependentes.mockResolvedValue([
      dependente(1, 'Mentorado A'),
      dependente(2, 'Mentorado B'),
      dependente(3, 'Mentorado C', 'Bloqueado'),
    ]);
  });

  it('expõe o carregamento enquanto a turma não responde', () => {
    classApi.getDependentes.mockReturnValue(new Promise(() => {}));

    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Carregando...');
    expect(screen.getByRole('main')).toHaveAttribute('aria-busy', 'true');
  });

  it('lista só os mentorados habilitados e inverte a ordem', async () => {
    renderPage();

    await screen.findByText('Mentorado A');
    expect(names()).toEqual(['Mentorado A', 'Mentorado B']);
    expect(screen.queryByText('Mentorado C')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));

    expect(names()).toEqual(['Mentorado B', 'Mentorado A']);
  });

  it('apresenta falha da consulta sem confundir com turma vazia e recupera ao repetir', async () => {
    classApi.getDependentes
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce([dependente(1, 'Mentorado A')]);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os dependentes');
    expect(screen.queryByText('Nenhum dado disponível para exibição.')).not.toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Mentorado A')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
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
