import type { ReactNode } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import ItemTable from './Item';
import ItemTableButton from './ItemButton';
import ItemButtonLink from './ItemButtonLink';
import ClickableItemTable from './ItemClickable';
import ItemDelete from './ItemDelete';
import ItemOnly from './ItemOnly';
import ItemReturn from './ItemReturn';
import { ResponsiveTable } from './ResponsiveTable';
import TableItemWithActions from './TableItemWithActions';

type Coluna = { key: string; label: string; weight: number };

const colunas = (...rotulos: string[]): Coluna[] =>
  rotulos.map((label, index) => ({ key: `c${index}`, label, weight: 1 }));

function Rota() {
  const location = useLocation();
  return (
    <output aria-label='rota atual'>
      {`${location.pathname}${location.search} ${JSON.stringify(location.state)}`}
    </output>
  );
}

const naTabela = (columns: Coluna[], linha: ReactNode) =>
  render(
    <MemoryRouter initialEntries={['/inicio']}>
      <ResponsiveTable label='Registros' columns={columns}>
        {linha}
      </ResponsiveTable>
      <Rota />
    </MemoryRouter>
  );

describe('linhas responsivas: contratos de colunas, rótulos e cliques', () => {
  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
  });

  describe('ItemTableButton', () => {
    it('usa o fundo alternado e aceita uma única ação', () => {
      const onClick1 = vi.fn();
      naTabela(
        colunas('Nome', 'Ações'),
        <ItemTableButton
          data={['Ana Silva']}
          rowIndex={1}
          onClick1={onClick1}
          icon1={<span>remover</span>}
          itemLabel='Ana Silva'
          actionLabels={['Remover']}
        />
      );

      expect(screen.getByRole('listitem')).toHaveClass('bg-surface-muted');
      expect(screen.getAllByRole('button')).toHaveLength(1);
      fireEvent.click(screen.getByRole('button', { name: 'Remover Ana Silva' }));
      expect(onClick1).toHaveBeenCalledOnce();
    });

    it('recusa colunas que não correspondem aos valores e à ação', () => {
      expect(() =>
        naTabela(
          colunas('Nome', 'E-mail', 'Ações'),
          <ItemTableButton
            data={['Ana Silva']}
            rowIndex={0}
            onClick1={vi.fn()}
            icon1={<span>remover</span>}
            itemLabel='Ana Silva'
            actionLabels={['Remover']}
          />
        )
      ).toThrow('Cada valor e a celula de acoes devem corresponder as colunas responsivas.');
    });

    it.each([
      ['sem identificação do registro', { actionLabels: ['Remover', 'Editar'] as const }],
      ['sem rótulos de ação', { itemLabel: 'Ana Silva' }],
      ['sem rótulo da segunda ação', { itemLabel: 'Ana Silva', actionLabels: ['Remover'] as const }],
    ])('recusa ações %s', (_caso, rotulos) => {
      expect(() =>
        naTabela(
          colunas('Nome', 'Ações'),
          <ItemTableButton
            data={['Ana Silva']}
            rowIndex={0}
            onClick1={vi.fn()}
            onClick2={vi.fn()}
            icon1={<span>remover</span>}
            icon2={<span>editar</span>}
            {...rotulos}
          />
        )
      ).toThrow('Acoes responsivas exigem nomes e identificacao do registro.');
    });
  });

  describe('ItemButtonLink', () => {
    const props = {
      data: ['01/09/2026', 'Ana Silva'],
      onClick1: vi.fn(),
      onClick2: vi.fn(),
      icon1: <span>recusar</span>,
      icon2: <span>aprovar</span>,
      destinationRoute: '/requests',
      id: 9,
    };

    it('usa o fundo alternado em linha ímpar', () => {
      naTabela(
        colunas('Data', 'Nome', 'Ações'),
        <ItemButtonLink
          {...props}
          rowIndex={3}
          itemLabel='Ana Silva'
          actionLabels={['Recusar', 'Aprovar']}
        />
      );

      expect(screen.getByRole('listitem')).toHaveClass('bg-surface-muted');
    });

    it('recusa colunas que não correspondem aos valores e às ações', () => {
      expect(() =>
        naTabela(
          colunas('Data', 'Ações'),
          <ItemButtonLink
            {...props}
            rowIndex={0}
            itemLabel='Ana Silva'
            actionLabels={['Recusar', 'Aprovar']}
          />
        )
      ).toThrow('Cada valor e a celula de acoes devem corresponder as colunas responsivas.');
    });

    it.each([
      ['sem identificação do registro', { actionLabels: ['Recusar', 'Aprovar'] as const }],
      ['sem rótulos de ação', { itemLabel: 'Ana Silva' }],
      ['sem rótulo da segunda ação', { itemLabel: 'Ana Silva', actionLabels: ['Recusar'] as const }],
    ])('recusa ações %s', (_caso, rotulos) => {
      expect(() =>
        naTabela(
          colunas('Data', 'Nome', 'Ações'),
          <ItemButtonLink {...props} rowIndex={0} {...rotulos} />
        )
      ).toThrow('Acoes responsivas exigem nomes e identificacao do registro.');
    });
  });

  describe('TableItemWithActions', () => {
    it('abre o detalhe ao clicar em uma célula sem controle interativo', () => {
      naTabela(
        colunas('Nome', 'Status'),
        <TableItemWithActions
          data={['Ana Silva', 'Habilitado']}
          rowIndex={1}
          destinationRoute='/admin/view-class'
          id={17}
          itemLabel='Ana Silva'
        />
      );

      expect(screen.getByRole('listitem')).toHaveClass('bg-surface-muted');
      fireEvent.click(screen.getByText('Habilitado'));

      expect(screen.getByRole('status', { name: 'rota atual' })).toHaveTextContent(
        '/admin/view-class?id=17 {"id":17}'
      );
    });

    it('chama onRowClick ao clicar em uma célula sem controle interativo', () => {
      const onRowClick = vi.fn();
      naTabela(
        colunas('Nome', 'Status'),
        <TableItemWithActions
          data={['Ana Silva', 'Habilitado']}
          rowIndex={0}
          destinationRoute='/admin/view-class'
          id={17}
          onRowClick={onRowClick}
          itemLabel='Ana Silva'
        />
      );

      fireEvent.click(screen.getByText('Habilitado'));

      expect(onRowClick).toHaveBeenCalledOnce();
      expect(screen.getByRole('status', { name: 'rota atual' })).toHaveTextContent(
        '/inicio null'
      );
    });

    it('recusa colunas divergentes e linha sem identificação', () => {
      expect(() =>
        naTabela(
          colunas('Nome'),
          <TableItemWithActions
            data={['Ana Silva', 'Habilitado']}
            rowIndex={0}
            destinationRoute='/admin/users'
            id={17}
            itemLabel='Ana Silva'
          />
        )
      ).toThrow('Cada valor deve corresponder a uma coluna responsiva.');

      expect(() =>
        naTabela(
          colunas('Nome', 'Status'),
          <TableItemWithActions
            data={['Ana Silva', 'Habilitado']}
            rowIndex={0}
            destinationRoute='/admin/users'
            id={17}
          />
        )
      ).toThrow('A linha responsiva exige identificação do registro.');
    });
  });

  describe('ItemReturn', () => {
    it('usa nomes de reserva para item sem nome e sem identificador', () => {
      naTabela(
        colunas('Item', 'Quantidade', 'Devolução', 'Justificativa'),
        <ItemReturn data={['', '2']} rowIndex={4} />
      );

      expect(screen.getByText('Não corresponde')).toBeInTheDocument();
      const devolucao = screen.getByLabelText('Devolução item');
      expect(devolucao).toHaveAttribute('id', 'return-switch-4-item');
      expect(screen.getByLabelText('Justificativa item')).toHaveAttribute(
        'id',
        'return-reason-4-item'
      );
    });

    it('recusa colunas que não correspondem aos valores e aos controles', () => {
      expect(() =>
        naTabela(
          colunas('Item', 'Devolução'),
          <ItemReturn data={['Béquer']} rowIndex={0} />
        )
      ).toThrow('Cada valor e controle de devolução devem corresponder às colunas responsivas.');
    });
  });

  describe('ItemDelete', () => {
    it('usa o fundo alternado e nomeia a ação de exclusão', () => {
      const onClick = vi.fn();
      naTabela(
        colunas('Nome', 'Ações'),
        <ItemDelete
          data={['Ana Silva']}
          rowIndex={1}
          onClick={onClick}
          icon1={<span>excluir</span>}
          itemLabel='Ana Silva'
          actionLabel='Excluir'
        />
      );

      expect(screen.getByRole('listitem')).toHaveClass('bg-surface-muted');
      fireEvent.click(screen.getByRole('button', { name: 'Excluir Ana Silva' }));
      expect(onClick).toHaveBeenCalledOnce();
    });

    it('recusa colunas divergentes e ação sem nome', () => {
      expect(() =>
        naTabela(
          colunas('Nome', 'E-mail', 'Ações'),
          <ItemDelete
            data={['Ana Silva']}
            rowIndex={0}
            onClick={vi.fn()}
            icon1={<span>excluir</span>}
            itemLabel='Ana Silva'
            actionLabel='Excluir'
          />
        )
      ).toThrow('Cada valor e a célula de ação devem corresponder às colunas responsivas.');

      expect(() =>
        naTabela(
          colunas('Nome', 'Ações'),
          <ItemDelete
            data={['Ana Silva']}
            rowIndex={0}
            onClick={vi.fn()}
            icon1={<span>excluir</span>}
            itemLabel='Ana Silva'
          />
        )
      ).toThrow('A ação responsiva exige nome e identificação do registro.');
    });
  });

  describe('ItemTable, ItemOnly e ClickableItemTable', () => {
    it('mostram textos de reserva para valores vazios e fundo alternado', () => {
      naTabela(
        colunas('Nome', 'Lote'),
        <>
          <ItemTable data={['Béquer', '']} rowIndex={1} />
          <ItemOnly data={['Proveta', '']} />
          <ClickableItemTable
            data={['Pipeta', 'L-1']}
            rowIndex={3}
            destinationRoute='/requests'
            id={5}
          />
        </>
      );

      const [linhaItem, linhaSomenteLeitura, linhaClicavel] =
        screen.getAllByRole('listitem');
      expect(linhaItem).toHaveClass('bg-surface-muted');
      expect(linhaItem).toHaveTextContent('Não corresponde');
      expect(linhaSomenteLeitura).toHaveTextContent('Não informado');
      expect(linhaClicavel).toHaveClass('bg-surface-muted');
    });

    it('recusam valores que não correspondem às colunas', () => {
      expect(() =>
        naTabela(colunas('Nome'), <ItemTable data={['Béquer', '2']} rowIndex={0} />)
      ).toThrow('Cada valor deve corresponder a uma coluna responsiva.');
      expect(() =>
        naTabela(colunas('Nome'), <ItemOnly data={['Béquer', '2']} />)
      ).toThrow('Cada valor deve corresponder a uma coluna responsiva.');
    });
  });
});
