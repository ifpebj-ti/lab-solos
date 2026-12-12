import { fireEvent, render, screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import LoanCreation from './LoanCreation';

const productApi = vi.hoisted(() => ({ getAllProducts: vi.fn() }));
const classApi = vi.hoisted(() => ({ getDependentes: vi.fn() }));
const loansApi = vi.hoisted(() => ({ createLoan: vi.fn() }));

vi.mock('@/integration/Product', () => productApi);
vi.mock('@/integration/Class', () => classApi);
vi.mock('@/integration/Loans', () => loansApi);
vi.mock('@/components/hooks/use-toast', () => ({ toast: vi.fn() }));
vi.mock('@/components/global/OpenSearch', () => ({ default: () => null }));
vi.mock('@/components/global/inputs/PopoverInput', () => ({
  default: ({
    title,
    unidades,
    value,
    onChange,
  }: {
    title: string;
    unidades: Array<{ value: string | boolean; label: string }>;
    value: string;
    onChange: (value: string) => void;
  }) => (
    <label>
      {title}
      <select aria-label={title} value={value} onChange={(event) => onChange(event.target.value)}>
        <option value=''>Selecione...</option>
        {unidades.map((option) => (
          <option key={String(option.value)} value={String(option.value)}>
            {option.label}
          </option>
        ))}
      </select>
    </label>
  ),
}));

const product = {
  id: 11,
  nomeProduto: 'Produto de teste',
  tipoProduto: 'Quimico',
  fornecedor: 'Fornecedor',
  quantidade: 10,
  quantidadeMinima: 1,
  localizacaoProduto: 'A1',
  dataFabricacao: null,
  dataValidade: null,
  status: 'Disponivel',
};

const dependent = {
  id: 501,
  nomeCompleto: 'Pessoa de teste',
  email: 'pessoa@example.invalid',
  telefone: null,
  dataIngresso: '2026-09-01',
  status: 'Habilitado',
  nivelUsuario: 'Mentorado',
  tipoUsuario: 'Academico',
  cidade: 'Belo Jardim',
  curso: 'ES',
  instituicao: 'IFPE',
  responsavel: null,
};

describe('LoanCreation: falha ao carregar os utilizadores', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    productApi.getAllProducts.mockResolvedValue([product]);
  });

  it('informa a falha dos dependentes, mantém os produtos e recupera ao repetir', async () => {
    classApi.getDependentes
      .mockRejectedValueOnce({ response: { status: 503 } })
      .mockResolvedValueOnce([dependent]);

    render(<LoanCreation />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar os dependentes');
    expect(
      within(screen.getByLabelText('Usuário')).queryByRole('option', { name: 'Pessoa de teste' })
    ).not.toBeInTheDocument();
    expect(
      await within(screen.getByLabelText('Item')).findByRole('option', {
        name: 'Produto de teste',
      })
    ).toBeInTheDocument();

    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));

    expect(await screen.findByRole('option', { name: 'Pessoa de teste' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
