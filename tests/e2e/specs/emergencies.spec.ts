import { request as pwRequest } from '@playwright/test';
import { test, expect, uid } from '../support/fixtures';
import { URLS } from '../support/stack';

// A driver reports an emergency through the real driver API; every admin page shows the red banner until someone
// acknowledges it, and the office then resolves it with a note.

test('driver emergency: banner on every page, acknowledge, resolve @smoke', async ({ page, data, api }) => {
  // Arrange a driver who can sign in, on a bus with a route.
  const d = await data.driver();
  const code = uid('E').replace(/\s/g, '').slice(0, 20);
  expect((await api.put(`/api/transportation/drivers/${d.id}/profile`, {
    data: { fullName: d.fullName, phone: d.phone, licenseNumber: d.licenseNumber, employeeCode: code },
  })).ok()).toBeTruthy();
  const route = await data.route();
  const bus = await data.bus(d.id, route.id);
  const issued = await (await api.post(`/api/transport-ops/drivers/${d.id}/activation-code`)).json();

  const anon = await pwRequest.newContext({ baseURL: URLS.api });
  const activated = await anon.post('/api/driver/auth/activate', {
    data: { employeeCode: code, activationCode: issued.code, newPassword: 'Driver123', deviceLabel: 'E2E phone' },
  });
  expect(activated.ok()).toBeTruthy();
  const token = (await activated.json()).token as string;
  const driver = await pwRequest.newContext({ baseURL: URLS.api, extraHTTPHeaders: { Authorization: `Bearer ${token}` } });
  const reported = await driver.post('/api/driver/emergencies', {
    data: { clientReportId: uid('sos').replace(/\s/g, ''), type: 'VehicleBreakdown', description: 'Engine stopped near the market', latitude: 21.17, longitude: 72.83 },
  });
  expect(reported.ok()).toBeTruthy();
  const emergency = await reported.json();
  expect(emergency.busNumber).toBe(bus.busNumber);

  // The banner appears on an unrelated page.
  await page.goto('/Students');
  const banner = page.locator('[data-cg-emergency-banner] [data-emergency-open]');
  await expect(banner).toBeVisible({ timeout: 15000 });
  await expect(banner).toContainText(`Vehicle breakdown on bus ${bus.busNumber}`);

  // Acknowledge, then resolve.
  await page.goto('/BusTrips/Emergencies');
  const card = page.locator(`[data-emergency="${emergency.emergencyId}"]`);
  await expect(card).toHaveAttribute('data-emergency-status', 'Open');
  await expect(card).toContainText('Engine stopped near the market');
  await card.locator('[data-acknowledge]').click();
  await expect(page.locator(`[data-emergency="${emergency.emergencyId}"]`)).toHaveAttribute('data-emergency-status', 'Acknowledged');

  const ack = await (await driver.get(`/api/driver/emergencies/${emergency.emergencyId}`)).json();
  expect(ack.status).toBe('Acknowledged');

  await page.locator(`[data-emergency="${emergency.emergencyId}"] input[name="resolution"]`).fill('Replacement bus sent; parents informed.');
  await page.locator(`[data-emergency="${emergency.emergencyId}"] [data-resolve]`).click();
  await expect(page.locator(`[data-emergency="${emergency.emergencyId}"]`)).toHaveAttribute('data-emergency-status', 'Resolved');

  await driver.dispose();
  await anon.dispose();
});
