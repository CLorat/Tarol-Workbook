// The admin's way on a laptop: a new checklist, its text written with the preview and the mistakes beside it, saved and
// published; the worker's start page then offers it. A text in the first format converts in one click, the language's
// description is copied for a chat AI, and Write with AI (the stand-in e2e/fake-ai.ts) puts its text into the editor.
import { expect, test } from '@playwright/test';

test('an admin writes, checks and publishes a checklist', async ({ page }) => {
    await page.goto('/#/checklists');
    await page.getByRole('button', { name: 'New checklist' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Title').fill('Inbound – E2E Spedition');
    await dialog.getByRole('button', { name: 'New checklist' }).click();
    await expect(page.getByRole('heading', { name: 'Inbound – E2E Spedition', level: 1 })).toBeVisible();

    await page.getByRole('link', { name: 'Edit the checklist text' }).click();
    await expect(page.getByRole('heading', { name: /Edit checklist/ })).toBeVisible();
    const source = page.getByLabel('Checklist text');
    await source.fill('# Arrival\nSeal intact: yes / no, expect yes\nPallets: count 1..x\n');
    // the server's parser answers with the mistake and its line
    await expect(page.getByRole('button', { name: 'Line 3' })).toBeVisible();
    await expect(page.getByRole('button', { name: /Publish as version 1/ })).toBeDisabled();
    await page.screenshot({ path: 'test-results/editor-mistake.png' });

    await source.fill(
        '# Arrival\nSeal intact: yes / no, expect yes\n  If no:\n    Shift lead informed\nPallets: count 1..40\nFor each pallet:\n  Pallet label: text\n\nIf Seal intact is no:\n  # Incident\n  Incident number: text\n',
    );
    await expect(page.getByText(/No mistakes\. 5 items/)).toBeVisible();
    await expect(page.getByText('If no', { exact: true })).toBeVisible();
    await expect(page.getByText('For each pallet (one per answer of “Pallets”)')).toBeVisible();
    await expect(page.getByText('If “Seal intact” is no')).toBeVisible();
    await page.getByRole('button', { name: 'Save draft' }).click();
    await expect(page.getByText('Draft saved', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: /Publish as version 1/ }).click();
    await expect(page.getByText('Workers fill in version 1.')).toBeVisible();
    await page.screenshot({ path: 'test-results/editor-published.png' });

    await page.goto('/#/start');
    await expect(page.getByRole('button', { name: /Inbound – E2E Spedition/ })).toBeVisible();
});

test('a text in the first format converts, the cheat sheet is correct, and the language is copied for a chat AI', async ({
    page,
    context,
}) => {
    await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    await page.goto('/#/checklists');
    await page.getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('dialog').getByLabel('Title').fill('Inbound – E2E old format');
    await page.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('link', { name: 'Edit the checklist text' }).click();

    const source = page.getByLabel('Checklist text');
    await source.fill('# Arrival\n- Seal intact {yes/no, expect yes}\n  - when no:\n    - Shift lead informed\n');
    await expect(page.getByText(/This text is in the first format/)).toBeVisible();
    await page.getByRole('button', { name: 'Convert', exact: true }).click();
    await expect(source).toHaveValue(
        '# Arrival\nSeal intact: yes / no, expect yes\n  If no:\n    Shift lead informed\n',
    );
    await expect(page.getByText(/This text is in the first format/)).toHaveCount(0);

    // the cheat sheet itself has no mistake
    await page.getByText('How to write a checklist').click();
    await source.fill((await page.locator('.help pre').first().textContent()) ?? '');
    await expect(page.getByText(/No mistakes\./)).toBeVisible();

    await page.getByText('The whole language').click();
    await expect(page.locator('.description')).toContainText('For each: questions asked once per pallet');
    await page.getByRole('button', { name: 'Copy for a chat AI' }).click();
    await expect(page.getByText(/Copied\./)).toBeVisible();
    const copied = await page.evaluate(() => navigator.clipboard.readText());
    expect(copied).toContain("Answer with the checklist's text only");
    expect(copied).toContain('# The checklist language');
    await page.screenshot({ path: 'test-results/editor-language.png', fullPage: true });
});

test('Write with AI puts the AI’s checklist into the editor, unsaved', async ({ page }) => {
    await page.goto('/#/checklists');
    await page.getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('dialog').getByLabel('Title').fill('Inbound – E2E AI');
    await page.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('link', { name: 'Edit the checklist text' }).click();

    await page.getByLabel(/Change with AI/).fill('Receiving: plate, seal, every pallet’s label');
    await page.getByRole('button', { name: 'Write with AI' }).click();
    await expect(page.getByLabel('Checklist text')).toHaveValue(/For each pallet:\n {2}Pallet label: text/);
    await expect(page.getByText('The AI wrote the checklist. Read it, then save.')).toBeVisible();
    await expect(page.getByText('Unsaved changes')).toBeVisible();
    await expect(page.getByText(/No mistakes\. 5 items/)).toBeVisible();
    await page.screenshot({ path: 'test-results/editor-ai.png' });
});
