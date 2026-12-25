// Text the event store can't keep (Tarol 0.8.0-beta.4, W-38): U+0000, and text that starts like Tarol's sealed fields ("tdp1.").
// The server answers 400 Text.Nul or Text.Reserved, and whoever typed it reads what to change, not "Something went wrong".
import { expect, test, type Page } from '@playwright/test';

const host = 'http://127.0.0.1:5080';
const reserved = 'A text can’t start with “tdp1.”. Put something before it.';

async function start(page: Page, reference: string, name: string): Promise<void> {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('standard');
    await page.getByRole('button', { name: /Inbound – standard/ }).click();
    await page.getByLabel('Delivery note or reference').fill(reference);
    await page.getByLabel('Your name').fill(name);
    await page.getByRole('button', { name: 'Start' }).click();
}

test('a worker reads why a name and an answer are refused, and goes on', async ({ page }) => {
    await start(page, 'LS-2026-00051', 'tdp1.Kim');
    await expect(page.getByRole('alert')).toHaveText(reserved);
    await page.getByLabel('Your name').fill('Kim');
    await page.getByRole('button', { name: 'Start' }).click();
    await page.waitForURL(/#\/runs\/[^/]+\/fill/);

    const item = page.locator('#item-remarks');
    await item.getByRole('textbox').first().fill('tdp1.pallet 3');
    await item.getByRole('button', { name: 'Save' }).click();
    await expect(item.getByRole('alert')).toHaveText(reserved);
    // a refusal while the worker waits is not kept on the phone
    await expect(page.getByText('Waiting to send', { exact: false })).toHaveCount(0);
    await item.getByRole('textbox').first().fill('pallet 3 is wet');
    await item.getByRole('button', { name: 'Save' }).click();
    await expect(item.getByText('✓ pallet 3 is wet')).toBeVisible();
    await expect(item.getByRole('alert')).toHaveCount(0);
});

test('an admin reads in the generated form why a title is refused', async ({ page }) => {
    await page.goto('/#/checklists');
    await page.getByRole('button', { name: 'New checklist' }).click();
    await page.getByLabel('Title').fill('tdp1.Inbound');
    await page.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await expect(page.getByRole('dialog').getByText(reserved)).toBeVisible();
});

test('why a cancellation’s reason is refused shows in the generated form', async ({ page }) => {
    await start(page, 'LS-2026-00052', 'Kim');
    await page.waitForURL(/#\/runs\/[^/]+\/fill/);
    await page.goto(page.url().replace(/\/fill$/, ''));
    await page.getByRole('button', { name: 'Actions' }).click();
    await page.getByRole('menuitem', { name: 'Cancel' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Reason').fill('tdp1.wrong truck');
    await dialog.getByRole('button').last().click();
    await page.screenshot({ path: 'test-results/refused-cancel.png' });
    await expect(dialog.getByText(reserved)).toBeVisible();
});

test('U+0000 is a 400 on its field, not a server error', async ({ request }) => {
    const refused = await request.post(`${host}/api/checklists`, {
        data: { title: 'before\0after', customer: null, description: null },
    });
    expect(refused.status(), await refused.text()).toBe(400);
    expect(((await refused.json()) as { errors: unknown }).errors).toEqual({ title: ['Text.Nul'] });
});
