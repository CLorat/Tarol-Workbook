// Check assets (W-49): an admin defines a type with its fields in the app, adds an asset and fills it in; what doesn't fit shows
// at its field; the history says who, when and why; a worker reads it on the phone and can change nothing.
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

test('an admin defines a type, and an asset of it is filled in and read', async ({ browser }) => {
    const admin = await as(browser, 'ada', 'admin');
    await admin.emulateMedia({ reducedMotion: 'reduce' });
    await admin.goto('/#/asset-types');
    await admin.getByLabel('New asset type').fill('Forklift');
    await admin.getByRole('button', { name: 'Create' }).click();
    await expect(admin.getByRole('heading', { name: 'Forklift' })).toBeVisible();

    const dialog = admin.getByRole('dialog');
    await admin.getByRole('button', { name: 'Add a field' }).click();
    await dialog.getByLabel('Label').fill('Operating hours');
    await dialog.getByLabel('Kind').selectOption('Whole number');
    await dialog.getByLabel('Unit').fill('h');
    await dialog.getByLabel('At least').fill('0');
    await dialog.getByRole('checkbox', { name: 'Required' }).check();
    await accessible(admin);
    // the two limits side by side stay inside the dialog
    const edge = (await dialog.boundingBox())!;
    const most = (await dialog.getByLabel('At most').boundingBox())!;
    expect(most.x + most.width).toBeLessThan(edge.x + edge.width);
    await admin.screenshot({ path: 'test-results/asset-field.png' });
    await dialog.getByRole('button', { name: 'Add a field' }).click();
    await expect(admin.getByText('Whole number · h · from 0 · Required')).toBeVisible();

    // a choice without entries is refused in words, and saved once it has some
    await admin.getByRole('button', { name: 'Add a field' }).click();
    await dialog.getByLabel('Label').fill('Fork');
    await dialog.getByLabel('Kind').selectOption('Choice');
    await dialog.getByRole('button', { name: 'Add a field' }).click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    await dialog.getByLabel('Choices').fill('straight\nbent\n');
    await dialog.getByRole('button', { name: 'Add a field' }).click();
    await expect(admin.getByText('Choice · straight / bent')).toBeVisible();
    // a text with a pattern: one that can't be read is refused in words, and people read what it means (W-53)
    await admin.getByRole('button', { name: 'Add a field' }).click();
    await dialog.getByLabel('Label').fill('Serial number');
    await dialog.getByLabel('Pattern').fill('SN-[0-9');
    await dialog.getByLabel('What it means').fill('SN- and five digits');
    await dialog.getByRole('button', { name: 'Add a field' }).click();
    await expect(dialog.getByRole('alert')).toContainText("The pattern can't be read");
    await dialog.getByLabel('Pattern').fill('SN-[0-9]{5}');
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset-field-pattern.png' });
    await dialog.getByRole('button', { name: 'Add a field' }).click();
    await expect(admin.getByText('Text · SN- and five digits')).toBeVisible();
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset-type.png' });

    // an asset of it: the required field is a to-do, never a refusal
    await admin.getByRole('link', { name: 'Back to the asset types' }).click();
    await admin.getByRole('link', { name: 'Back to the assets' }).click();
    await admin.getByLabel('Type', { exact: true }).selectOption('Forklift');
    await admin.getByRole('button', { name: 'New asset' }).click();
    await dialog.getByLabel('Number').fill('FL 7');
    await dialog.getByRole('button', { name: 'New asset' }).click();
    await expect(admin.getByRole('heading', { name: 'FL 7' })).toBeVisible();
    await admin.getByRole('button', { name: 'Edit' }).click();
    await admin.getByLabel('Serial number').fill('SN-12');
    await expect(admin.getByText("This isn't written as the field asks.")).toBeVisible();
    await admin.getByLabel('Serial number').fill('SN-12345');
    await expect(admin.getByText("This isn't written as the field asks.")).toHaveCount(0);
    await admin.getByRole('button', { name: 'Cancel' }).click();
    await expect(admin.getByText('Operating hours is not filled in.')).toBeVisible();

    await admin.getByRole('button', { name: 'Edit' }).click();
    const save = admin.getByRole('button', { name: 'Save' });
    await expect(save).toBeDisabled();
    await admin.getByLabel('Operating hours (h)').fill('-5');
    await expect(admin.getByText('The number is outside the limits.')).toBeVisible();
    await expect(save).toBeDisabled();
    await admin.getByLabel('Operating hours (h)').fill('4200');
    await admin.getByLabel('Fork').selectOption('bent');
    await admin.getByLabel('Reason').fill('Found at the yearly check');
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset-edit.png' });
    await save.click();

    await expect(admin.getByText('Operating hours is not filled in.')).toHaveCount(0);
    const changes = admin.getByRole('list').last().getByRole('listitem');
    await expect(changes).toHaveCount(3);
    await expect(changes.first()).toContainText('Fork: bent');
    await expect(changes.first()).toContainText('ada, ');
    await expect(changes.first()).toContainText('Found at the yearly check');
    await expect(changes.last()).toContainText('Added');
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/asset.png', fullPage: true });
    const page = admin.url();

    // the way back leads to the forklifts, not to the first type
    await admin.getByRole('link', { name: 'Back to the assets' }).click();
    await expect(admin.getByRole('link', { name: 'FL 7' })).toBeVisible();

    // the same number again is refused at its field
    await admin.getByRole('button', { name: 'New asset' }).click();
    await dialog.getByLabel('Number').fill('fl 7');
    await dialog.getByRole('button', { name: 'New asset' }).click();
    await expect(dialog.getByText('An asset of this type with this number exists.')).toBeVisible();

    // a worker reads it on the phone, and is offered nothing to change
    const worker = await as(browser, 'kim', 'worker', true);
    await worker.goto(page);
    await expect(worker.getByText('4,200 h').first()).toBeVisible();
    for (const name of ['Edit', 'Change the number', 'Retire'])
        await expect(worker.getByRole('button', { name })).toHaveCount(0);
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-asset.png', fullPage: true });
});

test('the example trailers are found by what is filled in', async ({ browser }) => {
    const admin = await as(browser, 'ada', 'admin');
    await admin.goto('/#/assets');
    await admin.getByLabel('Type', { exact: true }).selectOption('Trailer');
    const rows = admin.getByRole('table').getByRole('row');
    await expect(rows).toHaveCount(4);
    await expect(rows.nth(1)).toContainText('120,500 km');
    await expect(rows.nth(3)).toContainText('2 to do');
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/assets.png' });
    await admin.getByLabel('Find an asset').fill('rented');
    await expect(rows).toHaveCount(2);
    await expect(rows.nth(1)).toContainText('HH-TR 102');

    const worker = await as(browser, 'kim', 'worker', true);
    await worker.goto('/#/assets');
    await worker.getByLabel('Type', { exact: true }).selectOption('Trailer');
    await expect(worker.getByRole('link', { name: 'HH-TR 101' })).toBeVisible();
    await expect(worker.getByRole('button', { name: 'New asset' })).toHaveCount(0);
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-assets.png' });
});
