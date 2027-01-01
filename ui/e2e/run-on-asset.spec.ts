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
    await expect(known).not.toContainText('Side wall repaired');
});

test('what a completed checklist found out is known at the next handover', async ({ browser }) => {
    const worker = await as(browser, 'kim', 'worker', true);
    await chooseHandover(worker, 'R-2001');
    await worker.getByLabel('Trailer: number').fill('HH-TR 101');
    await worker.getByRole('button', { name: 'Start', exact: true }).click();
    const item = (key: string) => worker.locator(`#item-${key}`);
    await expect(item('mileage-read').getByText('Updates the Trailer: Mileage')).toBeVisible();
    await item('kind').getByRole('button', { name: 'return' }).click();
    // less than is known is a deviation: a typo is corrected before it is saved
    await expect(item('mileage-read').getByText('Expected: at least 120500 km')).toBeVisible();
    await item('mileage-read').getByRole('textbox').fill('12130');
    await expect(item('mileage-read').getByText(/^Deviation: expected at least 120500 km/)).toBeVisible();
    await worker.screenshot({ path: 'test-results/phone-below-known.png' });
    await item('mileage-read').getByLabel('Mileage read').fill('121300');
    await expect(item('mileage-read').getByText(/^Deviation/)).toHaveCount(0);
    await item('mileage-read').getByRole('button', { name: 'Save' }).click();
    await item('damage-on-the-trailer--new').getByRole('button', { name: 'No' }).click();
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

// the owner's example: back with a damage, photographed; the next worker sees it was known, and the office says it is repaired
test('a damage found on return is known at the next handover', async ({ browser }) => {
    const worker = await as(browser, 'kim', 'worker', true);
    const item = (key: string) => worker.locator(`#item-${key.replaceAll('.', '\\.')}`);
    const start = async (reference: string): Promise<void> => {
        await chooseHandover(worker, reference);
        await worker.getByLabel('Trailer: number').fill('HH-TR 103');
        await worker.getByRole('button', { name: 'Start', exact: true }).click();
        await item('kind').getByRole('button', { name: 'return' }).click();
    };
    const finish = async (): Promise<void> => {
        await item('mileage-read').getByRole('textbox').fill('5000');
        await item('mileage-read').getByRole('button', { name: 'Save' }).click();
        await item('trailer-is-now').getByRole('button', { name: 'free' }).click();
        await item('driver-s-name').getByRole('textbox').fill('Lee Park');
        await item('driver-s-name').getByRole('button', { name: 'Save' }).click();
        await worker.getByRole('button', { name: 'Complete the checklist' }).click();
        await worker.getByRole('button', { name: 'Complete now' }).click();
        await expect(
            worker.getByRole('region', { name: 'Changed on Trailer HH-TR 103 by this checklist' }),
        ).toBeVisible();
    };

    await start('R-3001');
    const fresh = item('damage-on-the-trailer--new');
    await fresh.getByRole('button', { name: 'Yes' }).click();
    await fresh.getByLabel(/note/i).fill('The driver hit a ramp');
    await fresh.getByRole('button', { name: 'Save' }).click();
    const count = item('damage-on-the-trailer--count');
    await count.getByRole('textbox').fill('1');
    await count.getByRole('button', { name: 'Save' }).click();
    const what = item('damage-on-the-trailer--each.1.damage-on-the-trailer--what');
    await what.getByRole('textbox').fill('Dent in the rear door');
    await what.getByRole('button', { name: 'Save' }).click();
    const photos = item('damage-on-the-trailer--each.1.damage-on-the-trailer--photos');
    const choosing = worker.waitForEvent('filechooser');
    await photos.getByRole('button', { name: 'Choose photo' }).click();
    await (await choosing).setFiles('e2e/fixtures/damage-1.jpg');
    await expect(photos.getByText(/^1 taken/)).toBeVisible();
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-damage-new.png', fullPage: true });
    await finish();

    await start('R-3002');
    const known = item('damage-on-the-trailer--1');
    await expect(known.getByText('Known damage 1: Dent in the rear door')).toBeVisible();
    await expect(known.getByText(/R-3001/)).toBeVisible();
    const photo = known.getByRole('img');
    await expect(photo).toBeVisible();
    await expect.poll(() => photo.evaluate((i: HTMLImageElement) => i.naturalWidth)).toBeGreaterThan(0);
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-damage-known.png', fullPage: true });
    await known.getByRole('button', { name: 'as known' }).click();
    await item('damage-on-the-trailer--new').getByRole('button', { name: 'No' }).click();
    await finish();
    const pdf = worker.waitForEvent('download');
    await worker.getByRole('link', { name: 'Download PDF' }).click();
    await (await pdf).saveAs('test-results/damage.pdf');

    const admin = await as(browser, 'ada', 'admin');
    await admin.goto('/#/assets');
    await admin.getByLabel('Type', { exact: true }).selectOption('Trailer');
    await expect(admin.getByRole('row', { name: /HH-TR 103/ })).toContainText('Damages: 1');
    await admin.screenshot({ path: 'test-results/assets-damaged.png', fullPage: true });
    await admin.getByRole('link', { name: 'HH-TR 103' }).click();
    const damages = admin.getByRole('region', { name: 'Damages' });
    await expect(damages.getByText('1. Dent in the rear door')).toBeVisible();
    await expect(damages.getByRole('link', { name: 'from checklist R-3001' })).toBeVisible();
    await expect(damages.getByRole('img')).toBeVisible();
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset-damages.png', fullPage: true });
    await damages.getByRole('button', { name: 'Correct' }).click();
    await admin.getByRole('dialog').getByLabel('Where and what').fill('Dent in the left rear door');
    await admin.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
    await expect(damages.getByText('1. Dent in the left rear door')).toBeVisible();
    await damages.getByRole('button', { name: 'Repaired' }).click();
    await expect(damages.getByText('No open damage.')).toBeVisible();
    await expect(damages.getByText('1 repaired')).toBeVisible();

    await start('R-3003');
    await expect(item('damage-on-the-trailer--new')).toBeVisible();
    await expect(item('damage-on-the-trailer--1')).toHaveCount(0);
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
