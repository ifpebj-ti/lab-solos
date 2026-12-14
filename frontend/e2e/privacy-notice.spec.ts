import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

test.use({ trace: 'off', screenshot: 'off' });

const viewports = [
  { name: '1280 px', width: 1280, height: 900 },
  { name: '390 px', width: 390, height: 844 },
];

async function expectNoSeriousViolations(page: import('@playwright/test').Page) {
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa'])
    .analyze();
  const serious = results.violations.filter(
    (violation) =>
      violation.impact === 'serious' || violation.impact === 'critical'
  );
  expect(serious).toEqual([]);
}

test('login abre o aviso de privacidade na mesma aba, com foco no h1', async ({
  page,
}) => {
  await page.goto('/');

  const link = page.getByRole('link', { name: 'Aviso de privacidade' });
  await expect(link).toHaveAttribute('href', '/privacidade');
  await link.focus();
  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(/\/privacidade$/);
  const heading = page.getByRole('heading', {
    level: 1,
    name: 'Aviso de Privacidade do LabOn',
  });
  await expect(heading).toBeFocused();
  await expect(page.getByRole('note')).toContainText(
    'ainda não teve manifestação da Controladoria do IFPE'
  );
});

test('cadastro abre o aviso de privacidade em nova aba, sem perder o formulário', async ({
  page,
  context,
}) => {
  await page.goto('/create-account');
  await page.getByLabel('Nome Completo').fill('Pessoa Sintética');

  const link = page.getByRole('link', {
    name: 'Aviso de privacidade (abre em nova aba)',
  });
  await expect(link).toHaveAttribute('href', '/privacidade');
  await expect(link).toHaveAttribute('target', '_blank');
  await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
  await link.focus();

  const [popup] = await Promise.all([
    context.waitForEvent('page'),
    page.keyboard.press('Enter'),
  ]);
  await popup.waitForLoadState();

  await expect(popup).toHaveURL(/\/privacidade$/);
  await expect(
    popup.getByRole('heading', { level: 1, name: 'Aviso de Privacidade do LabOn' })
  ).toBeFocused();
  await expect(page.getByLabel('Nome Completo')).toHaveValue('Pessoa Sintética');
});

for (const viewport of viewports) {
  test(`aviso de privacidade anônimo sem violações sérias do Axe em ${viewport.name}`, async ({
    page,
  }) => {
    await page.setViewportSize({
      width: viewport.width,
      height: viewport.height,
    });
    await page.goto('/privacidade');

    await expect(
      page.getByRole('heading', { level: 1, name: 'Aviso de Privacidade do LabOn' })
    ).toBeVisible();
    await expectNoSeriousViolations(page);
  });
}
