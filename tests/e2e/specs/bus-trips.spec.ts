import { test, expect, uid } from '../support/fixtures';

// Bus handover admin pages: Bus Trips, Stop issues, driver app access and school stops.

test('Bus Trips and Stop issues pages render @smoke', async ({ page }) => {
  await page.goto('/BusTrips');
  await expect(page.getByRole('heading', { name: 'Bus Trips', level: 1 })).toBeVisible();
  await expect(page.getByText(/authorised automatically/)).toBeVisible();

  await page.goto('/BusTrips/StopIssues');
  await expect(page.getByRole('heading', { name: 'Stop assignment issues', level: 1 })).toBeVisible();
});

test('route stop can be marked as the school stop', async ({ page, data }) => {
  const route = await data.route();
  await page.goto(`/Transportation/Route/${route.id}`);
  await page.locator('[data-cg-modal-open="stopAdd"]').first().click();
  const modal = page.locator('#stopAdd');
  await modal.getByLabel('Stop name').fill(uid('Gate'));
  await modal.locator('[data-stop-kind]').selectOption('School');
  await modal.locator('[data-stop-lat]').fill('21.170200');
  await modal.locator('[data-stop-lon]').fill('72.831100');
  await modal.getByRole('button', { name: 'Save stop' }).click();
  await expect(page.locator('[data-school-stop]')).toHaveCount(1);
  await expect(page.locator('[data-stop-coords]')).toHaveText('21.1702, 72.8311');
});

test('driver app access: activation code shown once, sign-in can be disabled', async ({ page, data, api }) => {
  const d = await data.driver();
  const code = uid('DRV').slice(0, 20);
  const put = await api.put(`/api/transportation/drivers/${d.id}/profile`, {
    data: { fullName: d.fullName, phone: d.phone, licenseNumber: d.licenseNumber, employeeCode: code },
  });
  expect(put.ok()).toBeTruthy();

  await page.goto(`/Transportation/Driver/${d.id}`);
  const card = page.locator('[data-driver-app]');
  await expect(card.locator('[data-login-state="off"]')).toBeVisible();
  await card.locator('[data-issue-code]').click();
  await expect(page.locator('[data-activation-code]')).toContainText(/[A-Z2-9]{5}-[A-Z2-9]{5}/);
  await expect(page.locator('[data-driver-app] [data-login-state="on"]')).toBeVisible();

  await page.reload();
  await expect(page.locator('[data-activation-code]')).toHaveCount(0); // shown once only

  await page.locator('[data-toggle-login]').click();
  await expect(page.locator('[data-driver-app] [data-login-state="off"]')).toBeVisible();
});
