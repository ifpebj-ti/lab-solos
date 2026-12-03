import { expect, test } from '@playwright/test';

import { scenarioData, seedE2eScenario } from '../infra/e2e-data';

type LinkedMentee = {
  email: string;
  nomeCompleto: string;
  status: string;
  nivelUsuario: string;
};

test.setTimeout(120_000);

test('mentor vê apenas o mentorado vinculado em Minha Turma', async ({
  page,
}) => {
  const scenario = `team-class-${process.pid}-${Date.now()}`;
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
  await expect(page).toHaveURL(/\/mentor\/?$/);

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
  const linkedMentees = (await rosterResponse.json()) as LinkedMentee[];
  expect(linkedMentees).toHaveLength(1);
  const linkedBorrower = linkedMentees[0];
  if (!linkedBorrower) {
    throw new Error('O seed E2E não preparou o mentorado vinculado.');
  }
  expect(linkedBorrower).toMatchObject({
    email: data.borrower.email,
    status: 'Habilitado',
    nivelUsuario: 'Mentorado',
  });
  expect(
    linkedMentees.some((mentee) =>
      mentee.nomeCompleto.startsWith('E2E Second Borrower ')
    )
  ).toBe(false);

  const turma = page.getByRole('region', { name: 'Minha turma' });
  const memberList = turma.getByRole('list', { name: 'Minha turma' });
  await expect(memberList.getByRole('listitem')).toHaveCount(1);
  await expect(
    memberList.getByText(linkedBorrower.nomeCompleto, { exact: true })
  ).toBeVisible();
  await expect(memberList.getByText(/^E2E Second Borrower /)).toHaveCount(0);

  const menteeCount = page
    .getByRole('article')
    .filter({ hasText: 'Mentorados' });
  await expect(menteeCount).toContainText('+1');
});
