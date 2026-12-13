import {
  expect,
  test,
  type APIRequestContext,
  type Locator,
  type Page,
} from '@playwright/test';

import { scenarioData, seedE2eScenario } from '../infra/e2e-data';

type Credentials = { email: string; password: string };

type AuthSession = {
  sessionCookie: string;
  csrfToken: string;
};

type ProductDetail = {
  id: number;
  nomeProduto: string;
  status: string;
};

const browserOrigin = new URL(
  process.env.E2E_BASE_URL ?? 'http://127.0.0.1:4173'
).origin;

const sessionHeaders = (session: AuthSession) => ({
  Cookie: `lab_solos_session=${session.sessionCookie}`,
  Origin: browserOrigin,
  'X-CSRF-Token': session.csrfToken,
});

const loginAsAdministrator = async (
  page: Page,
  apiUrl: string,
  credentials: Credentials
): Promise<AuthSession> => {
  await page.goto('/');
  const responsePromise = page.waitForResponse(
    (response) =>
      response.url().toLowerCase() === `${apiUrl}/auth/login`.toLowerCase() &&
      response.request().method() === 'POST'
  );

  await page.locator('input[name="email"]').fill(credentials.email);
  await page.locator('input[name="password"]').fill(credentials.password);
  await page.getByRole('button', { name: 'Submeter Login' }).click();

  expect((await responsePromise).status()).toBe(200);
  await expect(page).toHaveURL(/\/admin\/?$/);

  const session = (await page.evaluate(async (sessionApiUrl) => {
    const result = await fetch(`${sessionApiUrl}/Auth/session`, {
      credentials: 'include',
    });
    return result.json();
  }, apiUrl)) as { csrfToken: string };
  expect(session.csrfToken).toEqual(expect.any(String));

  const sessionCookie = (await page.context().cookies(apiUrl)).find(
    (cookie) => cookie.name === 'lab_solos_session'
  )?.value;
  if (!sessionCookie) {
    throw new Error('The browser did not retain its HttpOnly session cookie.');
  }

  return { csrfToken: session.csrfToken, sessionCookie };
};

const getProduct = async (
  request: APIRequestContext,
  apiUrl: string,
  session: AuthSession,
  productId: number
): Promise<ProductDetail> => {
  const response = await request.get(`${apiUrl}/Produtos/${productId}`, {
    headers: sessionHeaders(session),
  });
  expect(response.status()).toBe(200);
  return (await response.json()) as ProductDetail;
};

// Cria um produto `Disponivel` com massa sintética própria e abre o modal de
// edição dele como administrador.
const openEditModal = async (
  page: Page,
  request: APIRequestContext,
  label: string
) => {
  const scenario = `status-t016-${label}-${process.pid}-${Date.now()}`;
  const data = scenarioData(scenario);
  await seedE2eScenario(scenario);

  const pageErrors: string[] = [];
  page.on('pageerror', (error) => pageErrors.push(error.message));

  const admin = await loginAsAdministrator(
    page,
    data.apiUrl,
    data.administrator
  );

  const createResponse = await request.post(`${data.apiUrl}/Produtos`, {
    headers: sessionHeaders(admin),
    data: {
      nomeProduto: `T016 Produto ${scenario}`,
      tipo: 'Outro',
      quantidade: 5,
      quantidadeMinima: 1,
      localizacaoProduto: 'Prateleira sintética T016',
      unidadeMedida: 'Unidade',
      catmat: `T016-${label}-${Date.now()}`,
    },
  });
  expect(createResponse.status()).toBe(201);
  const { id: productId } = (await createResponse.json()) as { id: number };

  const readStatus = async () =>
    (await getProduct(request, data.apiUrl, admin, productId)).status;
  expect(await readStatus()).toBe('Disponivel');

  await page.goto(`/admin/verification?id=${productId}`);
  await page.getByRole('button', { name: 'Editar Produto' }).click();
  const dialog = page.getByRole('dialog', { name: 'Editar Produto' });
  // Pelo id: com a lista aberta, o restante do modal sai da árvore acessível.
  const statusTrigger = page.locator('#status');
  await expect(statusTrigger).toHaveText('Disponível');

  return {
    apiUrl: data.apiUrl,
    productId,
    pageErrors,
    dialog,
    statusTrigger,
    listbox: page.getByRole('listbox'),
    readStatus,
  };
};

const saveStatusChange = async (
  page: Page,
  dialog: Locator,
  apiUrl: string,
  productId: number,
  status: string
) => {
  const patchResponsePromise = page.waitForResponse(
    (response) =>
      response.url().toLowerCase() ===
        `${apiUrl}/produtos/${productId}`.toLowerCase() &&
      response.request().method() === 'PATCH'
  );
  await dialog.getByRole('button', { name: 'Salvar Alterações' }).click();
  const patchResponse = await patchResponsePromise;

  expect(patchResponse.request().postDataJSON()).toEqual([
    { op: 'replace', path: '/status', value: status },
  ]);
  expect(patchResponse.status()).toBe(200);
  await expect(dialog).toBeHidden();
};

test.describe('status no modal de edição de produto — T016', () => {
  test.setTimeout(180_000);

  test('escolhe outro status clicando no item e persiste', async ({
    page,
    request,
  }) => {
    const modal = await openEditModal(page, request, 'clique');

    await modal.statusTrigger.click();
    await modal.listbox
      .getByRole('option', { name: 'Danificado', exact: true })
      .click();

    await expect(modal.listbox).toHaveCount(0);
    await expect(modal.statusTrigger).toHaveText('Danificado');
    await expect(modal.statusTrigger).toBeFocused();
    await saveStatusChange(
      page,
      modal.dialog,
      modal.apiUrl,
      modal.productId,
      'Danificado'
    );
    expect(await modal.readStatus()).toBe('Danificado');

    await page.reload();
    await page.getByRole('button', { name: 'Editar Produto' }).click();
    await expect(modal.statusTrigger).toHaveText('Danificado');
    expect(modal.pageErrors).toEqual([]);
  });

  test('leva o foco à lista e permite escolher o status pelo teclado', async ({
    page,
    request,
  }) => {
    const modal = await openEditModal(page, request, 'teclado');
    const option = (name: string) =>
      modal.listbox.getByRole('option', { name, exact: true });

    await modal.statusTrigger.focus();
    await page.keyboard.press('Enter');
    await expect(option('Disponível')).toBeFocused();
    await page.keyboard.press('ArrowDown');
    await expect(option('Em Uso')).toBeFocused();
    await page.keyboard.press('ArrowDown');
    await expect(option('Danificado')).toBeFocused();
    await page.keyboard.press('Enter');

    await expect(modal.listbox).toHaveCount(0);
    await expect(modal.statusTrigger).toHaveText('Danificado');
    await expect(modal.statusTrigger).toBeFocused();
    await saveStatusChange(
      page,
      modal.dialog,
      modal.apiUrl,
      modal.productId,
      'Danificado'
    );
    expect(await modal.readStatus()).toBe('Danificado');
    expect(modal.pageErrors).toEqual([]);
  });
});

test.describe('fechar a lista de status sem fechar o modal — #563', () => {
  test.setTimeout(180_000);

  const editLocation = async (modal: Awaited<ReturnType<typeof openEditModal>>) => {
    const location = modal.dialog.locator('#localizacaoProduto');
    await location.fill('Prateleira editada #563');
    return location;
  };

  const expectOnlyListClosed = async (
    modal: Awaited<ReturnType<typeof openEditModal>>,
    page: Page
  ) => {
    await expect(modal.listbox).toHaveCount(0);
    await expect(modal.dialog).toBeVisible();
    await expect(modal.dialog.locator('#localizacaoProduto')).toHaveValue(
      'Prateleira editada #563'
    );
    // Um clique real em outro controle do modal só funciona se ele responde.
    await modal.dialog.locator('#nomeProduto').click();
    await expect(modal.dialog.locator('#nomeProduto')).toBeFocused();

    // Ao fechar o modal, a página não pode ficar travada (pointer-events: none).
    await modal.dialog.getByRole('button', { name: 'Cancelar' }).click();
    await expect(modal.dialog).toBeHidden();
    expect(
      await page.evaluate(() => document.body.style.pointerEvents)
    ).not.toBe('none');
    await page.getByRole('button', { name: 'Editar Produto' }).click();
    await expect(modal.dialog).toBeVisible();
  };

  test('Escape pelo teclado fecha só a lista', async ({ page, request }) => {
    const modal = await openEditModal(page, request, 'esc-teclado');
    await editLocation(modal);

    await modal.statusTrigger.focus();
    await page.keyboard.press('Enter');
    await expect(modal.listbox).toBeVisible();
    await page.keyboard.press('Escape');

    await expectOnlyListClosed(modal, page);
    expect(modal.pageErrors).toEqual([]);
  });

  test('clique no fundo escurecido fecha só a lista', async ({
    page,
    request,
  }) => {
    const modal = await openEditModal(page, request, 'fora-clique');
    await editLocation(modal);

    await modal.statusTrigger.click();
    await expect(modal.listbox).toBeVisible();
    await page.mouse.click(5, 5);

    await expectOnlyListClosed(modal, page);
    expect(modal.pageErrors).toEqual([]);
  });
});
