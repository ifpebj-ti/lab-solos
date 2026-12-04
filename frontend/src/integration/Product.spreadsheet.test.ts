import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';

import { server } from '@/test/msw/server';
import { establishTestSession } from '@/test/session';
import { getMaterialSpreadsheetCatalog } from './Product';

const catalogEndpoint = 'http://localhost:8080/api/Produtos/tipo/:tipo';

describe('catálogo de exportação de materiais', () => {
  it('consulta todas as páginas separadas por categoria e preserva os campos específicos', async () => {
    establishTestSession();
    const quimicos = Array.from({ length: 101 }, (_, index) => ({
      nomeProduto: `Químico ${index + 1}`,
      quantidade: 4,
      quantidadeMinima: 1,
      formulaQuimica: 'NaCl',
      pesoMolecular: 58.44,
      grupo: 'Sal',
      dataValidade: '2029-02-18',
    }));
    const vidrarias = [
      {
        nomeProduto: 'Pipeta',
        quantidade: 2,
        quantidadeMinima: 1,
        capacidade: 10,
        formato: 'Conica',
        material: 'VidroBorossilicato',
        graduada: true,
      },
    ];
    const productsByType = [quimicos, vidrarias, []];
    const requests: Array<{ type: number; page: number; pageSize: number }> = [];
    server.use(
      http.get(catalogEndpoint, ({ params, request }) => {
        const type = Number(params.tipo);
        const url = new URL(request.url);
        const page = Number(url.searchParams.get('pagina'));
        const pageSize = Number(url.searchParams.get('tamanhoPagina'));
        const items = productsByType[type];
        const start = (page - 1) * pageSize;
        requests.push({ type, page, pageSize });
        return HttpResponse.json({
          itens: items.slice(start, start + pageSize),
          pagina: page,
          tamanhoPagina: pageSize,
          totalItens: items.length,
          totalPaginas: Math.ceil(items.length / pageSize),
        });
      })
    );

    await expect(getMaterialSpreadsheetCatalog()).resolves.toEqual({
      Quimico: quimicos,
      Vidraria: vidrarias,
      Outro: [],
    });
    expect(requests).toHaveLength(4);
    expect(requests).toEqual(
      expect.arrayContaining([
        { type: 0, page: 1, pageSize: 100 },
        { type: 0, page: 2, pageSize: 100 },
        { type: 1, page: 1, pageSize: 100 },
        { type: 2, page: 1, pageSize: 100 },
      ])
    );
  });

  it('rejeita a exportação integral se alguma categoria falhar', async () => {
    establishTestSession();
    server.use(
      http.get(catalogEndpoint, ({ params }) =>
        params.tipo === '1'
          ? HttpResponse.json({ correlationId: 'ref-exportacao' }, { status: 500 })
          : HttpResponse.json({
              itens: [],
              pagina: 1,
              tamanhoPagina: 100,
              totalItens: 0,
              totalPaginas: 0,
            })
      )
    );

    await expect(getMaterialSpreadsheetCatalog()).rejects.toMatchObject({
      name: 'ApplicationError',
      status: 500,
      requestId: 'ref-exportacao',
    });
  });

  it('respeita a exigência de autenticação da lista', async () => {
    server.use(
      http.get(catalogEndpoint, () => new HttpResponse(null, { status: 401 }))
    );

    await expect(getMaterialSpreadsheetCatalog()).rejects.toMatchObject({
      name: 'ApplicationError',
      status: 401,
    });
  });
});
