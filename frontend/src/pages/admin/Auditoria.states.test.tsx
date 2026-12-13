import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import AuditoriaPage from './Auditoria';

const auditApi = vi.hoisted(() => ({
  exportarAuditoria: vi.fn(),
  gerarRelatorioAuditoria: vi.fn(),
  marcarLogComoNaoSuspeito: vi.fn(),
  marcarLogComoSuspeito: vi.fn(),
  obterLogsAuditoria: vi.fn(),
}));
const toastMock = vi.hoisted(() => vi.fn());

vi.mock('@/integration/Auditoria', () => auditApi);
vi.mock('@/components/hooks/use-toast', () => ({ toast: toastMock }));

const log = {
  id: 42,
  codigoEvento: 'FalhaOperacao',
  acao: 'Login',
  recurso: 'Produto',
  dataHoraUtc: '2026-11-20T12:30:00Z',
  origem: 'Aplicação',
  resultado: 'Negado',
  suspeita: true,
  categoriaDeteccao: 'Conta',
  codigoRegraDeteccao: 'logins-repetidos',
  versaoRegraDeteccao: 3,
  quantidadeObservadaDeteccao: 8,
  revisaoClassificacao: 1,
  historicoClassificacao: [],
};

const page = (overrides: Record<string, unknown> = {}) => ({
  itens: [log],
  pagina: 1,
  tamanhoPagina: 25,
  totalItens: 26,
  totalPaginas: 2,
  ...overrides,
});

const report = {
  totalLogs: 26,
  logsSuspeitos: 1,
  logsCriticos: 0,
  logsPorTipo: { Login: 26 },
  logsPorDia: { '2026-11-20': 26 },
  ultimosLogsSuspeitos: [log],
};

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const lastLogsFilter = () => {
  const { calls } = auditApi.obterLogsAuditoria.mock;
  return calls[calls.length - 1]?.[0];
};

const chooseOption = async (label: string, option: string) => {
  const filterLabel = screen.getByText(label).closest('label') as HTMLElement;
  fireEvent.click(within(filterLabel).getByRole('combobox'));
  fireEvent.click(await screen.findByRole('option', { name: option }));
};

const openReview = async () => {
  fireEvent.click(await screen.findByRole('button', { name: 'Remover suspeita' }));
  fireEvent.change(screen.getByLabelText('Justificativa da revisão'), {
    target: { value: 'Revisão humana concluída.' },
  });
};

describe('Auditoria: relatório, paginação, rascunho e revisão', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Element.prototype.scrollIntoView = vi.fn();
    auditApi.obterLogsAuditoria.mockResolvedValue(page());
    auditApi.gerarRelatorioAuditoria.mockResolvedValue(report);
    auditApi.marcarLogComoNaoSuspeito.mockResolvedValue(undefined);
    auditApi.marcarLogComoSuspeito.mockResolvedValue(undefined);
  });

  it('mantém os registros quando só o relatório falha e recupera o resumo ao repetir', async () => {
    auditApi.gerarRelatorioAuditoria
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce(report);

    render(<AuditoriaPage />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível gerar o relatório de auditoria');
    expect(screen.getByText('FalhaOperacao')).toBeInTheDocument();
    expect(screen.queryByText('Total de Logs')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Exportar CSV' })).toBeEnabled();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Total de Logs')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('trata resposta sem itens como página vazia', async () => {
    auditApi.obterLogsAuditoria.mockResolvedValue(
      page({ itens: undefined, totalItens: 0, totalPaginas: 0 })
    );

    render(<AuditoriaPage />);

    expect(
      await screen.findByText('Nenhum evento de auditoria encontrado para os filtros selecionados.')
    ).toBeInTheDocument();
    expect(screen.getByText('Página 1 de 1')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Anterior' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Próxima' })).toBeDisabled();
  });

  it('volta para a página anterior preservando a paginação', async () => {
    render(<AuditoriaPage />);
    await screen.findByText('FalhaOperacao');
    expect(screen.getByRole('button', { name: 'Anterior' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Próxima' }));
    await screen.findByText('Página 2 de 2');
    expect(lastLogsFilter()).toMatchObject({ pagina: 2, tamanhoPagina: 25 });

    fireEvent.click(screen.getByRole('button', { name: 'Anterior' }));
    await screen.findByText('Página 1 de 2');
    expect(lastLogsFilter()).toMatchObject({ pagina: 1, tamanhoPagina: 25 });
  });

  it('remove do rascunho os filtros apagados ou redefinidos para todos', async () => {
    render(<AuditoriaPage />);
    await screen.findByText('FalhaOperacao');

    const userId = screen.getByRole('spinbutton', { name: 'Usuário (ID)' });
    fireEvent.change(userId, { target: { value: '11' } });
    fireEvent.change(userId, { target: { value: '0' } });
    const resource = screen.getByLabelText('Recurso');
    fireEvent.change(resource, { target: { value: 'Produto' } });
    fireEvent.change(resource, { target: { value: '' } });
    const startDate = screen.getByRole('textbox', { name: 'Data inicial' });
    fireEvent.change(startDate, { target: { value: '01/11/2026' } });
    fireEvent.change(startDate, { target: { value: '' } });

    await chooseOption('Tipo de ação', 'Falha de login');
    await chooseOption('Tipo de ação', 'Todas as ações');
    await chooseOption('Nível de risco', 'Alto');
    await chooseOption('Nível de risco', 'Todos os níveis');
    await chooseOption('Classificação', 'Suspeitos');
    await chooseOption('Classificação', 'Todas');

    const callsBefore = auditApi.obterLogsAuditoria.mock.calls.length;
    fireEvent.click(screen.getByRole('button', { name: 'Aplicar filtros' }));

    await waitFor(() =>
      expect(auditApi.obterLogsAuditoria.mock.calls.length).toBeGreaterThan(callsBefore)
    );
    const applied = lastLogsFilter();
    expect(applied).toMatchObject({ pagina: 1, tamanhoPagina: 25 });
    for (const field of [
      'usuarioId',
      'recurso',
      'dataInicio',
      'tipoAcao',
      'nivelRisco',
      'apenasSuspeitas',
    ]) {
      expect(applied[field]).toBeUndefined();
    }
  });

  it('fecha a revisão por Escape sem registrar a classificação', async () => {
    render(<AuditoriaPage />);
    await openReview();

    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(auditApi.marcarLogComoNaoSuspeito).not.toHaveBeenCalled();
  });

  it('mantém a revisão aberta enquanto a gravação está em andamento', async () => {
    const saving = deferred<void>();
    auditApi.marcarLogComoNaoSuspeito.mockReturnValue(saving.promise);
    render(<AuditoriaPage />);
    await openReview();

    fireEvent.click(screen.getByRole('button', { name: 'Salvar revisão' }));
    expect(await screen.findByRole('button', { name: 'Salvando...' })).toBeDisabled();
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    expect(screen.getByRole('dialog')).toBeInTheDocument();

    saving.resolve();

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(toastMock).toHaveBeenCalledWith(
      expect.objectContaining({ title: 'Revisão registrada' })
    );
  });

  it.each([
    [
      'remover a suspeita',
      true,
      'Remover suspeita',
      'marcarLogComoNaoSuspeito',
      'Não foi possível remover a marcação de suspeita',
    ],
    [
      'marcar como suspeito',
      false,
      'Marcar suspeito',
      'marcarLogComoSuspeito',
      'Não foi possível marcar o registro como suspeito',
    ],
  ] as const)(
    'notifica a falha ao %s e mantém a justificativa para nova tentativa',
    async (_acao, suspeita, botao, operacao, titulo) => {
      auditApi.obterLogsAuditoria.mockResolvedValue(
        page({ itens: [{ ...log, suspeita }] })
      );
      auditApi[operacao].mockRejectedValue({ response: { status: 409 } });
      render(<AuditoriaPage />);

      fireEvent.click(await screen.findByRole('button', { name: botao }));
      fireEvent.change(screen.getByLabelText('Justificativa da revisão'), {
        target: { value: 'Justificativa registrada.' },
      });
      fireEvent.click(screen.getByRole('button', { name: 'Salvar revisão' }));

      await waitFor(() =>
        expect(toastMock).toHaveBeenCalledWith(
          expect.objectContaining({ title: titulo, variant: 'destructive' })
        )
      );
      expect(screen.getByRole('dialog')).toBeInTheDocument();
      expect(screen.getByLabelText('Justificativa da revisão')).toHaveValue(
        'Justificativa registrada.'
      );
      expect(await screen.findByRole('button', { name: 'Salvar revisão' })).toBeEnabled();
    }
  );
});
