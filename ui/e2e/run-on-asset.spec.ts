// A checklist about an asset (W-50), on the phone: the worker chooses the trailer, sees what is known about it, and the next one
// sees what changed in between; the finished checklist still says what was known then.
import AxeBuilder from '@axe-core/playwright';
import { devices, expect, test, type Browser, type Page } from '@playwright/test';

async function as(browser: Browser, user: string, roles: string, phone = false): Promise<Page> {
    const context = await browser.newContext({
        ...(phone ? devices['Pixel 7'] : { viewport: { width: 1440, height: 900 } }),
        baseURL: 'http://127.0.0.1:5174',
        extraHTTPHeaders: { 'X-Dev-User': user, 'X-Dev-Roles': roles },
    });
    return context.newPage();
}

async function accessible(page: Page): Promise<void> {
    const found = (await new AxeBuilder({ page }).analyze()).violations;
    expect(found.map((v) => `${v.id}: ${v.nodes[0]?.html ?? ''}`)).toEqual([]);
}

async function chooseHandover(worker: Page, reference: string): Promise<void> {
    await worker.goto('/#/start');
    await worker.getByLabel('Find a checklist').fill('handover');
    await worker.getByRole('button', { name: /Trailer – handover and return/ }).click();
    await worker.getByLabel('Delivery note or reference').fill(reference);
    await worker.getByLabel('Your name').fill('Kim Berger');
}

test('the worker sees what is known about the trailer', async ({ browser }) => {
    const worker = await as(browser, 'kim', 'worker', true);
    await chooseHandover(worker, 'R-1001');
    const start = worker.getByRole('button', { name: 'Start', exact: true });
    const number = worker.getByLabel('Trailer: number');
    // not without a trailer, and not with one there isn't
    await expect(worker.getByRole('button', { name: 'HH-TR 103' })).toBeVisible();
    await expect(start).toBeDisabled();
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-start-asset.png', fullPage: true });
    await number.fill('HH-TR 999');
    await expect(worker.getByText('No Trailer in use has this number.')).toBeVisible();
    await expect(start).toBeDisabled();
    // part of the number narrows the offer; a tap chooses
    await number.fill('102');
    await expect(worker.getByRole('button', { name: 'HH-TR 103' })).toHaveCount(0);
    await worker.getByRole('button', { name: 'HH-TR 102' }).click();
    await expect(number).toHaveValue('HH-TR 102');
    await start.click();

    const known = worker.getByRole('region', { name: 'Known about Trailer HH-TR 102' });
    await expect(known).toContainText('Scratch on the left side wall, known since November');
    await expect(known).toContainText('88,210 km');
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-known.png' });
    const first = worker.url();

    // the office notes the repair; the started checklist keeps what it showed, the next one shows the new state
    const admin = await as(browser, 'ada', 'admin');
    await admin.goto('/#/assets');
    await admin.getByLabel('Type', { exact: true }).selectOption('Trailer');
    await admin.getByRole('link', { name: 'HH-TR 102' }).click();
    await admin.getByRole('button', { name: 'Edit' }).click();
    await admin.getByLabel('Remarks').fill('Side wall repaired');
    await admin.getByRole('button', { name: 'Save' }).click();
    await expect(admin.getByText('Side wall repaired').first()).toBeVisible();

    await chooseHandover(worker, 'R-1002');
    // typed in small letters, as a phone does
    await number.fill('hh-tr 102');
    await expect(
        worker.getByText('There is a checklist in progress on it already: Trailer – handover and return, Kim Berger.'),
    ).toBeVisible();
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-start-open.png', fullPage: true });
    await start.click();
    await expect(known).toContainText('Side wall repaired');
    await worker.goto(first);
    await worker.reload();
    await expect(known).toContainText('Scratch on the left side wall');
});

test('what a completed checklist found out is known at the next handover', async ({ browser }) => {
    const worker = await as(browser, 'kim', 'worker', true);
    await chooseHandover(worker, 'R-2001');
    await worker.getByLabel('Trailer: number').fill('HH-TR 101');
    await worker.getByRole('button', { name: 'Start', exact: true }).click();
    const item = (key: string) => worker.locator(`#item-${key}`);
    await expect(item('mileage-read').getByText('Updates the Trailer: Mileage')).toBeVisible();
    await item('kind').getByRole('button', { name: 'return' }).click();
    await item('mileage-read').getByRole('textbox').fill('121300');
    await item('mileage-read').getByRole('button', { name: 'Save' }).click();
    await item('damage-that-isn-t-known-yet').getByRole('button', { name: 'No' }).click();
    await item('trailer-is-now').getByRole('button', { name: 'in the workshop' }).click();
    await item('remarks-for-the-next-handover').getByRole('textbox').fill('Dent in the rear door');
    await item('remarks-for-the-next-handover').getByRole('button', { name: 'Save' }).click();
    await item('driver-s-name').getByRole('textbox').fill('Lee Park');
    await item('driver-s-name').getByRole('button', { name: 'Save' }).click();
    await worker.getByRole('button', { name: 'Complete the checklist' }).click();
    await worker.getByRole('button', { name: 'Complete now' }).click();
    const changed = worker.getByRole('region', { name: 'Changed on Trailer HH-TR 101 by this checklist' });
    await expect(changed).toContainText('121,300 km');
    await expect(changed).toContainText('Dent in the rear door');
    await expect(worker.getByRole('region', { name: 'Known about Trailer HH-TR 101 at the start' })).toContainText(
        '120,500 km',
    );
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-changed.png', fullPage: true });

    // the next worker sees it
    await chooseHandover(worker, 'R-2002');
    await worker.getByLabel('Trailer: number').fill('HH-TR 101');
    await worker.getByRole('button', { name: 'Start', exact: true }).click();
    const known = worker.getByRole('region', { name: 'Known about Trailer HH-TR 101' });
    await expect(known).toContainText('Dent in the rear door');
    await expect(known).toContainText('121,300 km');

    // and the office sees where it comes from, and corrects it
    const admin = await as(browser, 'ada', 'admin');
    await admin.goto('/#/assets');
    await admin.getByLabel('Type', { exact: true }).selectOption('Trailer');
    await admin.getByRole('link', { name: 'HH-TR 101' }).click();
    await expect(admin.getByRole('link', { name: 'from checklist R-2001' }).first()).toBeVisible();
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset-from-checklist.png', fullPage: true });
    await admin.getByRole('button', { name: 'Edit' }).click();
    await admin.getByLabel('Mileage').fill('120900');
    await admin.getByRole('button', { name: 'Save' }).click();
    await expect(admin.getByText('120,900 km').first()).toBeVisible();
    await admin.getByRole('link', { name: 'from checklist R-2001' }).first().click();
    await expect(admin.getByRole('heading', { name: 'Trailer – handover and return' })).toBeVisible();
});

test('a checklist about a type there is not says so, and the editor shows what it is about', async ({ browser }) => {
    const admin = await as(browser, 'ada', 'admin,worker');
    await admin.goto('/#/checklists');
    await admin.getByRole('button', { name: 'New checklist' }).click();
    await admin.getByRole('dialog').getByLabel('Title').fill('E2E crane check');
    await admin.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await admin.getByRole('link', { name: 'Edit the checklist text' }).click();
    await admin.getByLabel('Checklist text').fill('Asset is Crane, show Load limit / Remarks\nHook locked: yes / no\n');
    await expect(
        admin.getByText('About an asset: Crane. Shows Load limit, Remarks as they are when a run starts.'),
    ).toBeVisible();
    await admin.getByRole('button', { name: 'Release version 1 for testing' }).click();
    await expect(admin.getByRole('link', { name: 'Version 1 is in test' })).toBeVisible();

    await admin.goto('/#/start');
    await admin.getByRole('button', { name: /TEST E2E crane check/ }).click();
    await expect(admin.getByText('There is no asset type “Crane”; an admin adds it under Assets.')).toBeVisible();
    await expect(admin.getByRole('button', { name: 'Start test run' })).toBeDisabled();
});
