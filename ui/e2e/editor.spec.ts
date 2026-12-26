// The admin's way on a laptop: a new checklist, its text written with the preview and the mistakes beside it, saved and
// released for testing; the worker's start page then offers it for test runs (testing.spec.ts goes on to the release). A line with a dash is a mistake, the language's
// description is copied for a chat AI, and Write with AI (the stand-in e2e/fake-ai.ts) puts its text into the editor.
import { expect, test } from '@playwright/test';

test('an admin writes, checks and releases a checklist for testing', async ({ page }) => {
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
    await expect(page.getByRole('button', { name: 'Release version 1 for testing' })).toBeDisabled();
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
    await page.getByRole('button', { name: 'Release version 1 for testing' }).click();
    await expect(page.getByRole('link', { name: 'Version 1 is in test' })).toBeVisible();
    await page.screenshot({ path: 'test-results/editor-in-test.png' });

    await page.goto('/#/start');
    // for a test run only: the one entry carries the mark
    await expect(page.getByRole('button', { name: /Inbound – E2E Spedition/ })).toHaveCount(1);
    await expect(page.getByRole('button', { name: /TEST Inbound – E2E Spedition/ })).toBeVisible();
});

test('a line with a dash is a mistake, the cheat sheet is correct, and the language is copied for a chat AI', async ({
    page,
    context,
}) => {
    await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    await page.goto('/#/checklists');
    await page.getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('dialog').getByLabel('Title').fill('Inbound – E2E language');
    await page.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await page.getByRole('link', { name: 'Edit the checklist text' }).click();

    const source = page.getByLabel('Checklist text');
    await source.fill('# Arrival\n- Seal intact {yes/no, expect yes}\n');
    await expect(page.getByText(/without a dash in front/)).toBeVisible();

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

test('an admin keeps the value lists, and a run takes its carrier from them', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('link', { name: 'Value lists' }).click();
    const lists = page.getByLabel('Lists', { exact: true });
    await expect(page.getByText('Carriers: 5 values · Docks: 4 values')).toBeVisible();
    // a mistake shows with its line while typing, and nothing is saved
    const saved = await lists.inputValue();
    await lists.fill('Hermes\n' + saved);
    await expect(page.getByRole('alert')).toHaveText(
        "Line 1: a value comes after a list's name: # Carriers, then one carrier per line.",
    );
    await expect(page.getByRole('button', { name: 'Save lists' })).toBeDisabled();
    await lists.fill(saved.replace('Rhenus\n', 'Rhenus\nUPS\n'));
    await expect(page.getByText('Carriers: 6 values · Docks: 4 values')).toBeVisible();
    await page.screenshot({ path: 'test-results/value-lists.png', fullPage: true });
    await page.getByRole('button', { name: 'Save lists' }).click();
    await expect(page.getByText('The lists are saved; runs started from now on use them.')).toBeVisible();

    // a run started now takes the carrier from the list: another is refused, the phone offers the list's values
    await page.goto('/#/start');
    await page.getByLabel('Find a checklist').fill('Outbound');
    await page.getByRole('button', { name: /Outbound – loading a truck/ }).click();
    await page.getByLabel('Delivery note or reference').fill('TO-E2E-LISTS');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    const carrier = page.locator('#item-carrier');
    await expect(carrier.getByText('Answer with: a value of Carriers')).toBeVisible();
    await expect(carrier.locator('datalist option')).toHaveCount(6);
    await carrier.getByRole('combobox').fill('Hermes');
    await carrier.getByRole('button', { name: 'Save' }).click();
    await expect(carrier.getByRole('alert')).toHaveText('This is not in the list Carriers. Pick one of its values.');
    await carrier.screenshot({ path: 'test-results/phone-not-in-list.png' });
    await carrier.getByRole('combobox').fill('UPS');
    await carrier.getByRole('button', { name: 'Save' }).click();
    await expect(carrier.getByText('✓ UPS')).toBeVisible();
    // expect from Docks: another dock is a deviation that needs a note
    const dock = page.locator('#item-loading-dock');
    await dock.getByRole('combobox').fill('Dock 9');
    await expect(dock.getByText('Deviation: expected a value of Docks. Say what happened.')).toBeVisible();
    await dock.screenshot({ path: 'test-results/phone-expected-list.png' });
});

test('without value lists the start form says who adds them', async ({ page }) => {
    // the answer of a host whose tenant never saved its lists (recorded from an unseeded host); the seeded one has them
    await page.route('**/api/runs', (route) =>
        route.request().method() === 'POST'
            ? route.fulfill({
                  status: 422,
                  contentType: 'application/problem+json',
                  body: JSON.stringify({
                      type: 'https://tools.ietf.org/html/rfc9110#section-15.5.23',
                      status: 422,
                      title: 'ValueLists.NotFound',
                      code: 'ValueLists.NotFound',
                      detail: 'ValueLists',
                  }),
              })
            : route.continue(),
    );
    await page.goto('/#/start');
    await page.getByLabel('Find a checklist').fill('Outbound');
    await page.getByRole('button', { name: /Outbound – loading a truck/ }).click();
    await page.getByLabel('Delivery note or reference').fill('TO-E2E-NONE');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await expect(page.getByRole('alert')).toHaveText(
        'The value lists are missing; an admin saves them under Value lists.',
    );
    await page.screenshot({ path: 'test-results/start-no-lists.png', fullPage: true });
});
