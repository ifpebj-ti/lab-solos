import { expect, test, type Locator, type Page } from '@playwright/test';
import ExcelJS from 'exceljs';

import { mockResponsiveSession } from './responsive-support';

const viewports = [
  { name: '375', width: 375, height: 812 },
  { name: '1440', width: 1440, height: 900 },
] as const;

const profiles = [
  {
    name: 'administrador',
    role: 'Administrador',
    home: '/admin/',
    profile: '/admin/profile',
    search: '/admin/search-material',
    searchTitle: /Pesquisa - Administrador/,
  },
  {
    name: 'mentor',
    role: 'Mentor',
    home: '/mentor/',
    profile: '/mentor/profile',
    search: '/mentor/search-material',
    searchTitle: /Pesquisa - Mentor/,
  },
  {
    name: 'mentorado',
    role: 'Mentorado',
    home: '/mentee/',
    profile: '/mentee/profile',
    search: '/mentee/search-material',
    searchTitle: /Pesquisa - Mentorado/,
  },
] as const;

const productFixture = {
  id: 101,
  nomeProduto: 'Produto sintético operacional',
  tipoProduto: 'Quimico',
  fornecedor: 'Fornecedor sintético',
  quantidade: 3,
  quantidadeMinima: 1,
  localizacaoProduto: 'Armário 1',
  dataFabricacao: '2026-09-01',
  dataValidade: '2027-09-01',
  status: 'Disponivel',
  unidadeMedida: 'ml',
};

const adminProductFixture = {
  ...productFixture,
  catmat: 'CAT-101',
  ultimaModificacao: '2026-11-23T00:00:00Z',
  lote: null,
  capacidadeMl: null,
  motivosAlerta: [],
};

const paginatedFixture = <T,>(item: T) => ({
  itens: [item],
  pagina: 1,
  tamanhoPagina: 100,
  totalItens: 1,
  totalPaginas: 1,
});

async function mockProductCatalog(page: Page) {
  await page.route(
    (url) => {
      const path = new URL(url).pathname;
      return path === '/api/Produtos' || path === '/api/Produtos/catalogo-administrativo';
    },
    (route) => {
      const isAdminCatalog = new URL(route.request().url()).pathname.endsWith(
        '/catalogo-administrativo'
      );
      return route.fulfill({
        json: isAdminCatalog
          ? paginatedFixture(adminProductFixture)
          : paginatedFixture(productFixture),
      });
    }
  );
}

const removedRoutes = [
  '/admin/view-info',
  '/admin/create-info',
  '/admin/insert/launch',
  '/boot',
  '/pre',
] as const;
const unknownProfileRoutes = [
  { path: '/admin/t010-unknown', role: 'Administrador' },
  { path: '/mentor/t010-unknown', role: 'Mentor' },
  { path: '/mentee/t010-unknown', role: 'Mentorado' },
] as const;

const page404Text = /P[aá]gina n[aã]o encontrada/i;
const removedSurfaceText =
  /UnderDevelopment|Labon Pro|em breve|Importar Planilha|InterLab/i;

async function getSidebar(page: Page, viewport: number) {
  if (viewport < 768) {
    const toggle = page.getByRole('button', {
      name: 'Abrir menu de navegação',
      exact: true,
    });
    await toggle.focus();
    await expect(toggle).toBeFocused();
    await page.keyboard.press('Enter');
  }

  const sidebar = page.locator('[data-sidebar="sidebar"]');
  await expect(sidebar).toBeVisible();
  return sidebar;
}

async function waitForProfileIdentity(sidebar: Locator, role: string) {
  await expect(sidebar.getByText(role, { exact: true })).toBeVisible();
  await expect(sidebar.getByText(/Pessoa/).first()).toBeVisible();
}

async function openRouteSearch(page: Page, trigger: Locator) {
  await trigger.focus();
  await expect(trigger).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(
    page.getByRole('heading', { name: 'Pesquisar Rotas' })
  ).toBeVisible();
}

async function openUserMenu(page: Page, trigger: Locator) {
  await trigger.focus();
  await expect(trigger).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('menu')).toBeVisible();
}

for (const profile of profiles) {
  for (const viewport of viewports) {
    test(`menu ${profile.name} permanece operacional em ${viewport.name}px`, async ({
      page,
    }) => {
      await page.setViewportSize(viewport);
      await mockResponsiveSession(page, profile.role);
      await page.goto(profile.home);

      const sidebar = await getSidebar(page, viewport.width);
      await waitForProfileIdentity(sidebar, profile.role);

      await expect(sidebar.getByText(/InterLab/i)).toHaveCount(0);
      await expect(sidebar.getByText('Extras', { exact: true })).toHaveCount(0);

      const userTrigger = sidebar.getByRole('button', { name: /Pessoa/ });
      await openUserMenu(page, userTrigger);
      const menu = page.getByRole('menu');
      await expect(menu).toBeVisible();
      await expect(menu.getByRole('menuitem', { name: 'Conta' })).toBeVisible();
      await expect(menu.getByRole('menuitem', { name: 'Sair' })).toBeVisible();
      await expect(menu.getByText(/Labon Pro|em breve/i)).toHaveCount(0);

      const account = menu.getByRole('menuitem', { name: 'Conta' });
      if (viewport.width >= 768) {
        await account.focus();
        await expect(account).toBeFocused();
      }
      await page.keyboard.press('Escape');
      await expect(menu).not.toBeVisible();
      if (viewport.width < 768) {
        await expect(sidebar).not.toBeVisible();
        const reopenedSidebar = await getSidebar(page, viewport.width);
        const reopenedUserTrigger = reopenedSidebar.getByRole('button', {
          name: /Pessoa/,
        });
        await openUserMenu(page, reopenedUserTrigger);
      } else {
        await expect(userTrigger).toBeFocused();
        await userTrigger.press('Enter');
        await expect(menu).toBeVisible();
      }
      await page
        .getByRole('menu')
        .getByRole('menuitem', { name: 'Conta' })
        .click();
      await expect(page).toHaveURL(new RegExp(`${profile.profile}/?$`));
      if (viewport.width < 768) {
        const closeSidebar = page
          .locator('[data-sidebar="sidebar"]')
          .getByRole('button', { name: 'Fechar Menu' });
        await closeSidebar.click();
        await expect(
          page.locator('[data-sidebar="sidebar"]')
        ).not.toBeVisible();
      }

      const main = page.getByRole('main');
      await expect(main.getByRole('heading', { name: 'Perfil' })).toBeVisible();
      await expect(main.getByText(/Pessoa/).first()).toBeVisible();
      if (profile.role === 'Administrador') {
        await expect(
          main.getByText(/Importar Planilha|Comunica.*InterLab/i)
        ).toHaveCount(0);
      }

      await mockProductCatalog(page);
      await page.goto(profile.search);
      await expect(
        main.getByRole('heading', { name: profile.searchTitle })
      ).toBeVisible();
      const products = main.getByRole('list', { name: 'Produtos' });
      await expect(products).toBeVisible();
      await expect(products.getByRole('listitem')).toHaveCount(1);

      const currentSidebar = await getSidebar(page, viewport.width);
      const currentUserTrigger = currentSidebar.getByRole('button', {
        name: /Pessoa/,
      });
      await currentUserTrigger.click();
      const currentMenu = page.getByRole('menu');
      await expect(currentMenu).toBeVisible();
      await currentMenu.getByRole('menuitem', { name: 'Sair' }).click();
      await expect(page).toHaveURL(/\/$/);
      const cookieNames = (await page.context().cookies()).map(
        (cookie) => cookie.name
      );
      expect(cookieNames).not.toContain('lab_solos_session');
      expect(cookieNames).not.toContain('doorKey');
      expect(cookieNames).not.toContain('rankID');
      expect(cookieNames).not.toContain('level');
      expect(
        await page.evaluate(() => sessionStorage.getItem('auth:session-context'))
      ).toBeNull();
      expect(
        await page.evaluate(() => sessionStorage.getItem('auth:csrf-token'))
      ).toBeNull();
    });
  }
}

for (const profile of profiles.filter(
  (candidate) => candidate.role !== 'Administrador'
)) {
  for (const viewport of viewports) {
    test(`home ${profile.name} preserva boas-vindas e busca em ${viewport.name}px`, async ({
      page,
    }) => {
      await page.setViewportSize(viewport);
      await mockResponsiveSession(page, profile.role);
      await mockProductCatalog(page);
      await page.goto(profile.home);

      const main = page.getByRole('main');
      await expect(main.getByRole('heading', { name: 'Home' })).toBeVisible();
      await expect(main.getByText(/Bem-vindo\(a\) ao Laborat/)).toBeVisible();
      await expect(main.locator('img')).toHaveCount(0);
      if (profile.role === 'Mentor') {
        await expect(main.getByRole('link', { name: /Solicita/ })).toBeVisible();
      } else {
        await expect(main.getByText(/Solicita/)).toHaveCount(0);
      }
      await expect(page.getByText(removedSurfaceText)).toHaveCount(0);

      const searchButton = main.getByRole('button');
      await expect(searchButton).toHaveCount(1);
      await openRouteSearch(page, searchButton);
      await page.getByPlaceholder('Pesquisar link').fill('Pesquisar Material');
      const searchOption = page.getByRole('option', {
        name: 'Pesquisar Material',
        exact: true,
      });
      await expect(searchOption).toBeVisible();
      await searchOption.click();
      await expect(page).toHaveURL(new RegExp(`${profile.search}/?$`));
      await expect(
        main.getByRole('heading', { name: profile.searchTitle })
      ).toBeVisible();
      await expect(main.getByRole('list', { name: 'Produtos' })).toBeVisible();
    });
  }
}

for (const viewport of viewports) {
  test(`jornada administrativa preserva cadastro, busca, conta e Settings em ${viewport.name}px`, async ({
    page,
  }) => {
    await page.setViewportSize(viewport);
    await mockResponsiveSession(page, 'Administrador');
    await mockProductCatalog(page);
    await page.route('**/api/Usuarios/4242/dependentes/aprovacao', (route) =>
      route.fulfill({ json: [] })
    );

    await page.goto('/admin/');
    let main = page.getByRole('main');
    await expect(main.getByRole('heading', { name: 'Home' })).toBeVisible();
    await expect(
      main.getByRole('link', { name: /^Produtos$/ })
    ).toHaveAttribute('href', '/admin/search-material');
    await expect(main.getByRole('link', { name: /^Usu/ })).toHaveAttribute(
      'href',
      '/admin/users'
    );
    await expect(main.locator('a[href="/admin/all-loans"]')).toBeVisible();

    await page.goto('/admin/profile');
    main = page.getByRole('main');
    await expect(main.getByRole('heading', { name: 'Perfil' })).toBeVisible();
    await expect(main.getByText(/Pessoa/).first()).toBeVisible();
    await expect(
      main.getByText(/Importar Planilha|Comunica.*InterLab/i)
    ).toHaveCount(0);

    await openRouteSearch(page, main.getByRole('button').first());
    await page
      .getByRole('option', { name: 'Solicitações de cadastro', exact: true })
      .click();
    await expect(page).toHaveURL(/\/admin\/register-request$/);
    await expect(
      page.getByRole('heading', { name: /Solicita.*cadastro/i })
    ).toBeVisible();

    await page.goto('/admin/search-material');
    main = page.getByRole('main');
    await expect(
      main.getByRole('heading', { name: /Pesquisa - Administrador/ })
    ).toBeVisible();
    await expect(main.getByRole('list', { name: 'Produtos' })).toBeVisible();

    await page.goto('/admin/insert');
    main = page.getByRole('main');
    await expect(
      main.getByRole('heading', { name: 'Adicionar Bens' })
    ).toBeVisible();
    for (const tabName of [/Qu/, /Vidr/, /Outros/]) {
      const tab = page.getByRole('tab', { name: tabName });
      await expect(tab).toBeVisible();
      await tab.click();
      const panel = page.getByRole('tabpanel');
      await expect(panel).toBeVisible();
      await expect(panel.getByLabel('Nome')).toBeVisible();
      await expect(
        panel.getByRole('button', { name: 'Baixar planilha modelo' })
      ).toBeVisible();
      await expect(
        panel.getByRole('button', { name: 'Importar planilha' })
      ).toBeVisible();
    }

    await page.goto('/admin/settings');
    main = page.getByRole('main');
    await expect(
      main.getByRole('heading', { name: /Configura/ })
    ).toBeVisible();
    await expect(
      main.getByRole('heading', { name: 'Alterar senha' })
    ).toBeVisible();
    await expect(main.getByText(/Adicione aqui as op/)).toHaveCount(0);
  });
}

test('baixa um modelo XLSX e importa o arquivo preenchido na categoria original', async ({
  page,
}) => {
  await mockResponsiveSession(page, 'Administrador');
  const imports: unknown[] = [];
  await page.route('**/api/Produtos/importacao/*', (route) => {
    imports.push(route.request().postDataJSON());
    expect(route.request().url()).toMatch(/\/importacao\/Outro$/);
    return route.fulfill({ status: 201, json: { cadastrados: 1 } });
  });
  await page.goto('/admin/insert');
  await page.getByRole('tab', { name: 'Outros' }).click();

  const [download] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: 'Baixar planilha modelo' }).click(),
  ]);
  expect(download.suggestedFilename()).toBe('modelo-outros.xlsx');

  const workbook = new ExcelJS.Workbook();
  await workbook.xlsx.read(await download.createReadStream());
  expect(workbook.worksheets.map((sheet) => sheet.name)).toEqual([
    'Outros',
    'Exemplo',
  ]);
  const example = workbook.getWorksheet('Exemplo')!;
  expect(example.getCell('F2').value).toBeInstanceOf(Date);
  expect(example.getCell('F2').numFmt).toBe('dd/mm/yyyy');
  const worksheet = workbook.getWorksheet('Outros')!;
  worksheet.getRow(2).values = [
    'Material sintético',
    'Fornecedor sintético',
    10,
    1,
    'Armário',
    new Date('2026-09-01T00:00:00.000Z'),
    new Date('2099-09-01T00:00:00.000Z'),
  ];

  const spreadsheet = {
    name: 'outros.xlsx',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    buffer: Buffer.from(await workbook.xlsx.writeBuffer()),
  };
  await page.getByRole('tab', { name: 'Vidrarias' }).click();
  await page.getByLabel('Arquivo .xlsx').setInputFiles(spreadsheet);
  await expect(page.getByRole('alert')).toContainText('aba Vidrarias');
  expect(imports).toEqual([]);

  await page.getByRole('tab', { name: 'Outros' }).click();
  const [picker] = await Promise.all([
    page.waitForEvent('filechooser'),
    page.getByRole('button', { name: 'Importar planilha' }).click(),
  ]);
  await picker.setFiles(spreadsheet);
  await expect(
    page.getByRole('status').filter({ hasText: '1 material cadastrado.' })
  ).toBeVisible();
  expect(imports).toEqual([
    {
      linhas: [
        {
          linha: 2,
          produto: {
            tipo: 'Outro',
            nomeProduto: 'Material sintético',
            fornecedor: 'Fornecedor sintético',
            quantidade: 10,
            quantidadeMinima: 1,
            localizacaoProduto: 'Armário',
            dataFabricacao: '2026-09-01',
            dataValidade: '2099-09-01',
          },
        },
      ],
    },
  ]);
});

for (const removedRoute of removedRoutes) {
  for (const session of ['visitante', 'sessao-sintetica'] as const) {
    test(`${removedRoute} exibe Page404 para ${session}, sem APIs de negócio`, async ({
      page,
    }) => {
      const apiRequests: string[] = [];
      page.on('request', (request) => {
        const pathname = new URL(request.url()).pathname;
        if (pathname.startsWith('/api/') && pathname !== '/api/Auth/session') {
          apiRequests.push(request.url());
        }
      });

      for (const query of ['', '?legacy=true']) {
        await page.context().clearCookies();
        if (session === 'sessao-sintetica') {
          await mockResponsiveSession(page, 'Administrador');
        }

        await page.goto(`${removedRoute}${query}`);
        await expect(page.getByText(page404Text)).toBeVisible();
        await expect(page.getByText(removedSurfaceText)).toHaveCount(0);
        expect(apiRequests).toEqual([]);

        await page.reload();
        await expect(page.getByText(page404Text)).toBeVisible();
        await expect(page.getByText(removedSurfaceText)).toHaveCount(0);
        expect(apiRequests).toEqual([]);
      }
    });
  }
}

for (const { path, role } of unknownProfileRoutes) {
  test(`${path} exibe Page404 sem APIs de negócio e mantém o resultado após reload`, async ({
    page,
  }) => {
    const apiRequests: string[] = [];
    await mockResponsiveSession(page, role);
    page.on('request', (request) => {
      const pathname = new URL(request.url()).pathname;
      if (pathname.startsWith('/api/') && pathname !== '/api/Auth/session') {
        apiRequests.push(request.url());
      }
    });

    await page.goto(`${path}?origem=t010`);
    await expect(page.getByText(page404Text)).toBeVisible();
    expect(apiRequests).toEqual([]);

    await page.reload();
    await expect(page.getByText(page404Text)).toBeVisible();
    expect(apiRequests).toEqual([]);
  });
}

for (const viewport of viewports) {
  test(`superfícies públicas operacionais em ${viewport.name}px`, async ({
    page,
  }) => {
    await page.setViewportSize(viewport);
    await page.goto('/');

    await expect(
      page.getByRole('button', { name: 'Submeter Login' })
    ).toBeVisible();
    await expect(
      page.getByRole('link', { name: /Crie a sua agora/ })
    ).toBeVisible();
    await expect(
      page.getByRole('link', { name: /Esqueceu sua senha/ })
    ).toBeVisible();

    await page.getByRole('link', { name: /Crie a sua agora/ }).click();
    await expect(page).toHaveURL(/\/create-account$/);
    await expect(
      page.getByRole('button', { name: 'Criar Conta' })
    ).toBeVisible();
    await expect(page.getByRole('combobox')).toBeVisible();
    await expect(page.getByLabel('Nome Completo')).toBeVisible();

    await page.goto('/');
    await page.getByRole('link', { name: /Esqueceu sua senha/ }).click();
    await expect(page).toHaveURL(/\/forgot-your-password$/);
    await expect(page.getByLabel('Email', { exact: true })).toBeVisible();
    await expect(
      page.getByRole('button', { name: /Enviar e-mail de recuper/ })
    ).toBeVisible();
  });
}
