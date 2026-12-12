import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { Link, MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import ClassLoan from './ClassLoan';

const classApi = vi.hoisted(() => ({ getLoansByClass: vi.fn() }));

vi.mock('@/integration/Class', () => classApi);
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));

const loan = (
  id: number,
  nomeCompleto: string | null,
  extra: Record<string, unknown> = {}
) => ({
  id,
  dataRealizacao: `2026-09-0${id % 10}T10:00:00`,
  dataDevolucao: null,
  dataAprovacao: '2026-09-01T11:00:00',
  status: 'Aprovado',
  produtos: [],
  solicitanteId: id,
  solicitante: nomeCompleto === null ? null : { id, nomeCompleto, email: `${id}@test.invalid` },
  aprovadorId: 2,
  aprovador: null,
  ...extra,
});

const loans = [
  loan(3101, 'Maria Souza', { dataDevolucao: '2026-09-10T10:00:00', status: 'Devolvido' }),
  loan(3202, 'João Lima', { status: 'Não devolvido' }),
  loan(3303, 'Ana Costa', { dataDevolucao: undefined, status: 'Não devolvido' }),
];

const deferred = <T,>() => {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
};

const renderPage = (entry = '/admin/view-history-class-by-id?id=7') =>
  render(
    <MemoryRouter initialEntries={[entry]}>
      <Link to='/admin/view-history-class-by-id?id=8'>Outra turma</Link>
      <ClassLoan />
    </MemoryRouter>
  );

const rowIds = () =>
  within(screen.getByRole('list', { name: 'Histórico de empréstimos da turma' }))
    .queryAllByRole('link')
    .map((link) => link.textContent);

const followUp = (title: string) =>
  screen.getByText(title).closest('article') as HTMLElement;

describe('ClassLoan: contagens, filtros e respostas concorrentes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    Element.prototype.scrollIntoView = vi.fn();
    classApi.getLoansByClass.mockResolvedValue(loans);
  });

  it('conta devolvidos e não devolvidos, inclusive sem data informada', async () => {
    renderPage();

    await screen.findByText('Maria Souza');
    expect(within(followUp('Devolvidos')).getByText('+1')).toBeInTheDocument();
    expect(within(followUp('Não devolvidos')).getByText('+2')).toBeInTheDocument();
  });

  it('pesquisa pelo nome do mentorado ou pelo número do empréstimo', async () => {
    renderPage();
    await screen.findByText('Maria Souza');
    const search = screen.getByRole('textbox', { name: 'Pesquisar' });

    fireEvent.change(search, { target: { value: 'joão' } });
    expect(rowIds()).toEqual(['3202']);

    fireEvent.change(search, { target: { value: '3303' } });
    expect(rowIds()).toEqual(['3303']);

    fireEvent.change(search, { target: { value: 'inexistente' } });
    expect(screen.getByText('Nenhum dado disponível para exibição.')).toBeInTheDocument();
  });

  it('filtra pelo status selecionado e inverte a ordem por data', async () => {
    renderPage();
    await screen.findByText('Maria Souza');
    expect(rowIds()).toEqual(['3101', '3202', '3303']);

    fireEvent.click(screen.getByRole('button', { name: 'Inverter ordem' }));
    expect(rowIds()).toEqual(['3303', '3202', '3101']);

    fireEvent.click(screen.getByRole('combobox'));
    fireEvent.click(await screen.findByRole('option', { name: 'Não devolvido' }));
    expect(rowIds()).toEqual(['3303', '3202']);
  });

  it('identifica empréstimo sem mentorado como não informado', async () => {
    classApi.getLoansByClass.mockResolvedValue([loan(3404, null)]);

    renderPage();

    const list = await screen.findByRole('list', { name: 'Histórico de empréstimos da turma' });
    expect(within(list).getByText('Não informado')).toBeInTheDocument();
  });

  it('repete a consulta após falha transitória', async () => {
    classApi.getLoansByClass
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce(loans);

    renderPage();

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os empréstimos da turma');
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByText('Maria Souza')).toBeInTheDocument();
    expect(classApi.getLoansByClass).toHaveBeenCalledTimes(2);
  });

  it('descarta a lista da turma anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    classApi.getLoansByClass
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce([loan(3505, 'Turma nova')]);

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outra turma' }));
    expect(await screen.findByText('Turma nova')).toBeInTheDocument();
    expect(classApi.getLoansByClass).toHaveBeenLastCalledWith({ id: 8 });

    await act(async () => {
      first.resolve(loans);
    });

    expect(screen.getByText('Turma nova')).toBeInTheDocument();
    expect(screen.queryByText('Maria Souza')).not.toBeInTheDocument();
  });

  it('ignora a falha atrasada da turma anterior quando a URL muda', async () => {
    const first = deferred<unknown>();
    classApi.getLoansByClass
      .mockReturnValueOnce(first.promise)
      .mockResolvedValueOnce([loan(3505, 'Turma nova')]);

    renderPage();
    fireEvent.click(screen.getByRole('link', { name: 'Outra turma' }));
    expect(await screen.findByText('Turma nova')).toBeInTheDocument();

    await act(async () => {
      first.reject({ response: { status: 500 } });
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('Turma nova')).toBeInTheDocument();
  });

  it('registra a falha no console de depuração apenas em desenvolvimento', async () => {
    const debug = vi.spyOn(console, 'debug').mockImplementation(() => {});
    const falha = { response: { status: 503 } };
    classApi.getLoansByClass.mockRejectedValue(falha);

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
