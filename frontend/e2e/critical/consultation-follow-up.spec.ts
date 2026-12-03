import { expect, test } from '@playwright/test';

import { scenarioData, seedE2eScenario } from '../infra/e2e-data';

type LinkedMentee = {
  id: number;
  email: string;
  nomeCompleto: string;
  status: string;
  nivelUsuario: string;
};

test.setTimeout(120_000);

test('mentor consulta o perfil e histórico do mentorado vinculado pela interface', async ({
  page,
}) => {
  const scenario = `consultation-${process.pid}-${Date.now()}`;
  await seedE2eScenario(scenario);
  const data = scenarioData(scenario);

  await page.goto('/');
  const loginResponsePromise = page.waitForResponse(
    (response) =>
      response.url() === `${data.apiUrl}/Auth/login` &&
      response.request().method() === 'POST'
  );
  await page.locator('input[name="email"]').fill(data.mentor.email);
  await page.locator('input[name="password"]').fill(data.mentor.password);
  await page.getByRole('button', { name: 'Submeter Login' }).click();
  expect((await loginResponsePromise).status()).toBe(200);

  const rosterResponsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === 'GET' &&
      /^\/api\/Usuarios\/\d+\/dependentes$/.test(
        new URL(response.url()).pathname
      )
  );
  await page.goto('/mentor/my-class');
  await expect(
    page.getByRole('heading', { name: 'Minha Turma' })
  ).toBeVisible();

  const rosterResponse = await rosterResponsePromise;
  expect(rosterResponse.status()).toBe(200);
  const mentees = (await rosterResponse.json()) as LinkedMentee[];
  const borrower = mentees.find((mentee) => mentee.email === data.borrower.email);
  expect(borrower).toMatchObject({
    status: 'Habilitado',
    nivelUsuario: 'Mentorado',
  });
  if (!borrower) {
    throw new Error('O seed E2E não preparou o mentorado vinculado.');
  }
  expect(mentees).toHaveLength(1);

  const profileResponsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === 'GET' &&
      new URL(response.url()).pathname === `/api/Usuarios/${borrower.id}`
  );
  const historyResponsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === 'GET' &&
      new URL(response.url()).pathname ===
        `/api/Emprestimos/usuario/${borrower.id}`
  );
  await page.getByRole('link', { name: borrower.nomeCompleto, exact: true }).click();

  const [profileResponse, historyResponse] = await Promise.all([
    profileResponsePromise,
    historyResponsePromise,
  ]);
  expect(profileResponse.status()).toBe(200);
  expect(historyResponse.status()).toBe(200);
  expect(await profileResponse.json()).toMatchObject({
    id: borrower.id,
    email: data.borrower.email,
    nivelUsuario: 'Mentorado',
  });
  expect(await historyResponse.json()).toEqual([]);

  await expect(
    page.getByRole('heading', { name: 'Histórico de Mentorados' })
  ).toBeVisible();
  await expect(
    page.getByText(borrower.nomeCompleto, { exact: true })
  ).toBeVisible();
  await expect(page.getByText(data.borrower.email, { exact: true })).toBeVisible();
  await expect(
    page.getByText('Este mentorado ainda não possui empréstimos registrados.')
  ).toBeVisible();
});
