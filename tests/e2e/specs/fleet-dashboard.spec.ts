import { test, expect } from '../support/fixtures';

// The live fleet page: KPIs, the map and the bus table, filled from the API and refreshed by fleet.js.
test('live fleet lists buses in service with driver and route @smoke', async ({ page, data }) => {
  const d = await data.driver();
  const route = await data.route();
  const bus = await data.bus(d.id, route.id);

  await page.goto('/BusTrips/Fleet');
  await expect(page.getByRole('heading', { name: 'Live fleet', level: 1 })).toBeVisible();
  const row = page.locator(`[data-fleet-bus="${bus.id}"]`);
  await expect(row).toContainText(`Bus ${bus.busNumber}`);
  await expect(row).toContainText(d.fullName);
  await expect(row).toContainText(route.routeName);
  await expect(row).toContainText('No trip');
  await expect(page.locator('[data-kpi="trips"]')).not.toHaveText('—');
  await expect(page.locator('#fleetMap.leaflet-container')).toBeVisible();
  await expect(page.locator('[data-fleet-updated]')).toContainText('Updated');
});
