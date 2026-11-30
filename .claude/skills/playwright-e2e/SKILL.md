---
name: playwright-e2e
description: Run, debug and extend ChildGuard's Playwright end-to-end suite (tests/e2e). Use when asked to run E2E/UI/browser tests, add a test for a page or workflow, reproduce a UI bug, check responsive layout or accessibility, or verify an AdminWeb change in a real browser.
---

# ChildGuard Playwright E2E

The suite lives in `tests/e2e` and runs against an **isolated stack it starts itself**: never against the developer's running system or `childguard_db`.

## Run

```powershell
cd tests/e2e
npx playwright test                                  # everything (~3 min)
npx playwright test --project=setup --project=chromium specs/students.spec.ts
npx playwright test -g "pickup"                      # by title
node support/summary.js                              # totals, failures, axe violations
npx playwright show-report                           # HTML report
```

`--reporter=line` replaces the configured reporters, so `results.json` and the HTML report are not written. Redirect output to a file instead (`*> .e2e\last-run.txt`) when you need them.

Requirements: local MySQL/MariaDB as root with no password (XAMPP default), .NET 10 SDK, `dotnet-ef`, Node. First time: `npm ci` then `npx playwright install chromium firefox webkit`.

## How the stack works (support/stack.ts)

- `globalSetup` builds API and AdminWeb into `.e2e/bin` (a running dev system locks the normal `bin`), creates `childguard_e2e_<12 hex>`, applies migrations, then starts: face stub `:8101`, API `:5375`, AdminWeb `:5180`. `globalTeardown` kills them and drops the database (`CG_E2E_KEEP_DB=1` keeps it).
- Random admin per run, stored in `.e2e/state.json` (gitignored). The `setup` project signs in through the login page and saves `.e2e/admin.json`.
- Logs: `.e2e/api.log`, `.e2e/adminweb.log`, `.e2e/face-stub.log`. Check these first when a test fails with a 4xx/5xx.
- Email/push are off. Guardian OTPs are read from `api.log` (Development logs them).
- Face service is `support/face-stub.js` (same HTTP contract). Control it from a test: `face.willMatch(true|false)`, `face.failNext(detail, status)`, `face.calls()`.

## Projects

`setup` → `chromium` (full suite, fake camera) · `firefox`/`webkit` (tests tagged `@smoke`) · `responsive` (5 viewports, `responsive.spec.ts`) · `profile` (runs last as `setup`'s teardown because it changes the only admin's password).

## Writing tests

Import from `../support/fixtures`, not `@playwright/test`:

```ts
import { test, expect, uid, toast, PNG_1PX } from '../support/fixtures';

test('…', async ({ page, data, api }) => {
  const s = await data.student();          // arrange via the real admin API
  const card = await data.card(s.id);
  await data.scan(card.cardUid, 'SchoolArrival');
  await page.goto(`/Students/Details/${s.id}`);
  expect(await toast(page)).toContain('…'); // TempData toasts after post-redirect-get
});
```

- `data.*` builders: `student`, `guardian`, `link`, `card`, `device`, `scan`, `setGuardianPassword`, `driver`, `route`, `bus`. `guardianSession(phone, pw)` signs a guardian in via OTP.
- Use `uid('Prefix')` for names; tests run 3 workers in parallel on one database, so never assert global counts exactly.
- The auto fixture `errorWatch` **fails any test** with a console error, uncaught exception, 5xx, failed request, broken asset or 404 fetch. If a test provokes one on purpose, declare it: `test.use({ allowErrors: [/status of 400/] })`.
- Forms with `data-cg-confirm` open `window.confirm`; Playwright dismisses dialogs by default, so add `page.once('dialog', d => d.accept())` before clicking.
- Prefer roles/labels; the app's stable hooks are `data-cg-*` attributes (`data-cg-filter`, `data-cg-sort`, `data-cg-tab`, `data-cg-modal-open`, `tr[data-row]`).
- A tab panel is hidden until its `[data-cg-tab]` is active; deep-link with `#tabname` from a different page.
- Tag the core path of a module `@smoke` so it also runs on Firefox and WebKit.
- A confirmed open bug: mark with `test.fail(process.env.CG_E2E_SHOW_BUGS !== '1', 'BUG-xxx: …')` and record it in `reports/TEST-REPORT.md`.

## Rules

- Never point the suite at `childguard_db` or the dev ports (5275/5080). Never weaken auth or authorization to make a test pass.
- When a test fails, find the root cause in the app before changing the test; add a regression assertion with the fix.
- After AdminWeb changes, rerun the full suite: it rebuilds the stack automatically.
