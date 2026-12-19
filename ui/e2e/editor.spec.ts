// The admin's way on a laptop: a new checklist, its text written with the preview and the mistakes beside it, saved and
// published; the worker's start page then offers it.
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
    await source.fill('# Arrival\n\n- Seal intact {yes/no, expect yes}\n- Pallets {count 1..x}\n');
    // the server's parser answers with the mistake and its line
    await expect(page.getByRole('button', { name: 'Line 4' })).toBeVisible();
    await expect(page.getByRole('button', { name: /Publish as version 1/ })).toBeDisabled();
    await page.screenshot({ path: 'test-results/editor-mistake.png' });

    await source.fill(
        '# Arrival\n\n- Seal intact {yes/no, expect yes}\n  - when no:\n    - Shift lead informed\n- Pallets {count 1..40}\n',
    );
    await expect(page.getByText(/No mistakes\. 3 items/)).toBeVisible();
    await expect(page.getByText('when no')).toBeVisible();
    await page.getByRole('button', { name: 'Save draft' }).click();
    await expect(page.getByText('Draft saved', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: /Publish as version 1/ }).click();
    await expect(page.getByText('Workers fill in version 1.')).toBeVisible();
    await page.screenshot({ path: 'test-results/editor-published.png' });

    await page.goto('/#/start');
    await expect(page.getByRole('button', { name: /Inbound – E2E Spedition/ })).toBeVisible();
});
