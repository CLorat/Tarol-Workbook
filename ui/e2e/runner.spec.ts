// The worker's way on a phone: choose a published checklist, start it with a reference and a name, answer every item (a
// condition shows more items, a deviation asks for a note), see what is still open, complete it and get the PDF. On the seeded
// backend (seed/checklists.json).
import AxeBuilder from '@axe-core/playwright';
import { devices, expect, test, type Page } from '@playwright/test';

// a phone's screen, touch and user agent (a device's defaultBrowserType can't be set inside a file)
const pixel = devices['Pixel 7'];
test.use({
    viewport: pixel.viewport,
    userAgent: pixel.userAgent,
    deviceScaleFactor: pixel.deviceScaleFactor,
    isMobile: pixel.isMobile,
    hasTouch: pixel.hasTouch,
});

const item = (page: Page, key: string) => page.locator(`#item-${key}`);

async function typeAnswer(page: Page, key: string, value: string): Promise<void> {
    await item(page, key).getByRole('textbox').first().fill(value);
    await item(page, key).getByRole('button', { name: 'Save' }).click();
    await expect(item(page, key).getByText(`✓ ${value}`)).toBeVisible();
}

// a saved answer changes only with a reason: the dialog asks for it
async function giveReason(page: Page, reason: string): Promise<void> {
    const dialog = page.getByRole('dialog', { name: 'Why does it change?' });
    await expect(dialog).toBeVisible();
    await dialog.getByRole('textbox', { name: 'Reason for the change' }).fill(reason);
    await dialog.getByRole('button', { name: 'Save the change' }).click();
    await expect(dialog).toBeHidden();
}

async function choose(page: Page, key: string, choice: string): Promise<void> {
    const button = item(page, key).getByRole('button', { name: choice, exact: true });
    await button.click();
    await expect(button).toHaveAttribute('aria-pressed', 'true');
}

async function tick(page: Page, key: string): Promise<void> {
    const button = item(page, key).getByRole('button', { name: 'Done' });
    await button.click();
    await expect(item(page, key).getByRole('button', { name: '✓ Done' })).toHaveAttribute('aria-pressed', 'true');
}

// Complete opens the report; its own button completes the run
async function complete(page: Page): Promise<void> {
    await page.getByRole('button', { name: 'Complete the checklist' }).click();
    await expect(page.getByRole('heading', { name: 'Read the report, then complete' })).toBeFocused();
    await expect(page.getByText('Completed. The checklist is saved.')).toHaveCount(0);
    await page.getByRole('button', { name: 'Complete now' }).click();
}

test('a worker fills in a checklist on a phone and downloads the PDF', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Start a checklist', level: 1 })).toBeVisible();
    // the run the seed left open is offered to continue
    await expect(page.getByRole('link', { name: /MÜ-88213/ })).toBeVisible();
    await page.getByLabel('Find a checklist').fill('standard');
    await page.getByRole('button', { name: /Inbound – standard/ }).click();
    // the checklist says what its reference looks like: the form shows it and refuses another
    await expect(
        page.getByText('Scan it from the delivery note or type it: LS-, the year and five digits.'),
    ).toBeVisible();
    await page.getByLabel('Delivery note or reference').fill('LS-E2E-1');
    await page.getByLabel('Your name').fill('Kim');
    await page.getByRole('button', { name: 'Start' }).click();
    await expect(page.getByRole('alert')).toHaveText('This doesn’t fit: LS-, the year and five digits.');
    await page.screenshot({ path: 'test-results/phone-reference-refused.png' });
    // a hand scanner types the reference and Enter: the Enter moves on to the name instead of starting half filled
    await page.getByLabel('Delivery note or reference').fill('LS-2026-00001');
    await page.getByLabel('Delivery note or reference').press('Enter');
    await expect(page.getByLabel('Your name')).toBeFocused();
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();

    await expect(page.getByRole('heading', { name: 'Inbound – standard', level: 1 })).toBeVisible();
    await expect(page.getByText('0 of 10 answered')).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-start-run.png' });
    const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(axe.violations.map((v) => `${v.id}: ${v.nodes[0]?.target.join(' ') ?? ''}`)).toEqual([]);

    await typeAnswer(page, 'truck-licence-plate', 'HH-AB 123');
    // the delivery note has a pattern: another answer is refused with what it means, until it fits
    await expect(
        item(page, 'delivery-note-number').getByText('Answer with: LS-, the year and five digits'),
    ).toBeVisible();
    await item(page, 'delivery-note-number').getByRole('textbox').fill('LS-E2E-1');
    await item(page, 'delivery-note-number').getByRole('button', { name: 'Save' }).click();
    await expect(item(page, 'delivery-note-number').getByRole('alert')).toHaveText(
        'This doesn’t fit: LS-, the year and five digits, e.g. LS-2026-04711.',
    );
    await item(page, 'delivery-note-number').screenshot({ path: 'test-results/phone-pattern-refused.png' });
    await typeAnswer(page, 'delivery-note-number', 'LS-2026-00001');
    // a seal that is not intact shows the items below it and asks for a note
    await item(page, 'seal-intact').getByRole('button', { name: 'No', exact: true }).click();
    await expect(item(page, 'seal-intact').getByText(/Deviation: expected yes/)).toBeVisible();
    await item(page, 'seal-intact').getByLabel('Note').fill('Seal missing, driver says it was never set.');
    await item(page, 'seal-intact').getByRole('button', { name: 'Save' }).click();
    await expect(item(page, 'shift-lead-informed')).toBeVisible();
    await tick(page, 'shift-lead-informed');
    await choose(page, 'load-secured', 'Yes');
    await typeAnswer(page, 'pallets-as-per-delivery-note', '12');
    // same as the delivery note: another count warns while it is typed and only saves with a note
    await item(page, 'pallets-received').getByRole('textbox').fill('11');
    await expect(
        item(page, 'pallets-received').getByText('Not the same as Pallets as per delivery note (12).', {
            exact: false,
        }),
    ).toBeVisible();
    await expect(item(page, 'pallets-received').getByRole('button', { name: 'Save' })).toBeDisabled();
    await item(page, 'pallets-received').screenshot({ path: 'test-results/phone-same-as.png' });
    await typeAnswer(page, 'pallets-received', '12');
    await choose(page, 'pallet-condition', 'ok');
    await expect(item(page, 'what-is-damaged')).toHaveCount(0);

    // two items are still open: Complete names them and stays off
    await expect(page.getByText('2 required items are still open.')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Complete the checklist' })).toBeDisabled();
    await tick(page, 'goods-dry-and-covered');
    await tick(page, 'goods-receipt-booked-in-the-wms');

    await complete(page);
    await expect(page.getByText('Completed. The checklist is saved.').first()).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-completed.png' });
    const download = page.waitForEvent('download');
    await page.getByRole('link', { name: 'Download PDF' }).click();
    const pdf = await download;
    expect(pdf.suggestedFilename()).toMatch(/^ls-2026-00001.*\.pdf$/);
});

test('a changed answer needs a reason, replaces the earlier one and survives a reload', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('link', { name: /MÜ-88213/ }).click();
    await expect(page.getByRole('heading', { name: /Müller GmbH/, level: 1 })).toBeVisible();
    const temperature = item(page, 'load-space-temperature');
    await expect(temperature.getByText('Saved. A change asks for a reason.')).toBeVisible();
    const saved = (await temperature.locator('.saved').textContent()) ?? '';
    // out of range: a deviation, which needs a note
    await temperature.getByRole('textbox').first().fill('9');
    await expect(temperature.getByText(/Deviation: expected 2 to 7 °C/)).toBeVisible();
    await temperature.getByLabel('Note').fill('Cooling unit failed, goods refused.');
    await temperature.getByRole('button', { name: 'Save' }).click();
    // without a reason nothing changes: the saved answer shows again
    await page.getByRole('button', { name: 'Keep the saved answer' }).click();
    await expect(temperature.locator('.saved')).toHaveText(saved);
    await temperature.getByRole('textbox').first().fill('9');
    await temperature.getByLabel('Note').fill('Cooling unit failed, goods refused.');
    await temperature.getByRole('button', { name: 'Save' }).click();
    await giveReason(page, 'Read off the wrong display');
    await expect(temperature.getByText('✓ 9 °C')).toBeVisible();
    await page.reload();
    await expect(item(page, 'load-space-temperature').getByText('✓ 9 °C')).toBeVisible();
    await expect(item(page, 'load-space-temperature')).toHaveClass(/deviation/);
});

test('one scan of a pallet label fills SSCC, batch and best before', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('link', { name: /MÜ-88213/ }).click();
    const label = item(page, 'pallet-label-of-the-sample');
    // a helper: the questions it fills are required, the code itself is not
    await expect(
        label.getByText('Scan to fill SSCC, Batch, Best before of the sample, or answer them yourself.'),
    ).toBeVisible();
    // a hand scanner types the code and Enter
    const code = label.getByRole('textbox').first();
    await code.fill('340123450000000017;CH-4711');
    await code.press('Enter');
    await expect(label.getByText('The code has 2 parts; this scan takes 3, separated by “;”.')).toBeVisible();
    await code.fill('340123450000000017;CH-4711;270331');
    await code.press('Enter');
    await expect(item(page, 'sscc').getByText('✓ 340123450000000017')).toBeVisible();
    await expect(item(page, 'batch').getByText('✓ CH-4711')).toBeVisible();
    await expect(item(page, 'best-before-of-the-sample').getByText('✓ 2027-03-31')).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-split-scan.png', fullPage: true });
});

test('a GS1 label fills SSCC, batch and best before of its own pallet', async ({ page }) => {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('Outbound');
    await page.getByRole('button', { name: /Outbound – loading a truck/ }).click();
    await page.getByLabel('Delivery note or reference').fill('TO-E2E-1');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await typeAnswer(page, 'pallets-loaded', '2');
    const at = (key: string) => page.locator(`[id="item-pallet.2.${key}"]`);
    // raw GS1 as a camera reads a GS1 DataMatrix: GS after the batch, which has no fixed length
    const code = at('sscc-label').getByRole('textbox').first();
    await code.fill('CH-4711');
    await code.press('Enter');
    await expect(at('sscc-label').getByText('The code is no GS1 code.')).toBeVisible();
    await code.fill('00340123450000000031' + '10L-2026-12\u001d' + '15270600');
    await code.press('Enter');
    await expect(at('sscc').getByText('✓ 340123450000000031')).toBeVisible();
    await expect(at('batch').getByText('✓ L-2026-12')).toBeVisible();
    await expect(at('best-before').getByText('✓ 2027-06-30')).toBeVisible();
    // pallet 1 stays open
    await expect(page.locator('[id="item-pallet.1.sscc"]').getByText('✓')).toHaveCount(0);
    // the SSCC is unique: pallet 1 with pallet 2's SSCC is a deviation that needs a note
    const first = page.locator('[id="item-pallet.1.sscc"]');
    // check GS1: the rule shows, and a mistyped digit is refused (by the phone; the server would refuse it too)
    await expect(first.getByText('Answer with: a valid GS1 check digit')).toBeVisible();
    await first.getByRole('textbox').first().fill('340123450000000025');
    await first.getByRole('button', { name: 'Save' }).click();
    await expect(first.getByRole('alert')).toHaveText('The check digit is wrong. Scan or type it again.');
    await first.screenshot({ path: 'test-results/phone-check-digit.png' });
    // unique across runs: the seed's run TO-2026-0815 loaded this SSCC already; the server finds it, the phone asks for a note
    await first.getByRole('textbox').first().fill('340123450000000017');
    await expect(
        first.getByText(/^Run TO-2026-0815 \(\d{4}-\d{2}-\d{2}, .+\) has this answer already\./),
    ).toBeVisible();
    await expect(first.getByRole('button', { name: 'Save' })).toBeDisabled();
    // the refusal of the mistyped digit went away with the typing
    await expect(first.getByRole('alert')).toHaveCount(0);
    await first.screenshot({ path: 'test-results/phone-other-run.png' });
    // the warning shows while it is typed, and only a note saves it
    await first.getByRole('textbox').first().fill('340123450000000031');
    await expect(first.getByText('Pallet 2 has this answer already.', { exact: false })).toBeVisible();
    await expect(first.getByRole('button', { name: 'Save' })).toBeDisabled();
    await first.screenshot({ path: 'test-results/phone-duplicate-warning.png' });
    await first.getByLabel('Note').fill('Two labels with one SSCC; supplier told');
    await first.getByRole('button', { name: 'Save' }).click();
    await expect(first.getByText('✓ 340123450000000031')).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-duplicate-sscc.png', fullPage: true });
});

test('a repeat asks per carton, and an answer shows a whole section with rows the worker adds', async ({ page }) => {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('Returns');
    await page.getByRole('button', { name: /Returns – Nordhafen Textil/ }).click();
    await page.getByLabel('Delivery note or reference').fill('RT-E2E-1');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await expect(page.getByRole('heading', { name: /Returns – Nordhafen Textil/, level: 1 })).toBeVisible();

    await typeAnswer(page, 'return-note-number', 'RN-77');
    await typeAnswer(page, 'cartons-announced', '2');
    await typeAnswer(page, 'cartons-received', '2');
    // one heading and one set of questions per carton
    await expect(page.getByRole('heading', { name: 'Carton 1', level: 3 })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Carton 2', level: 3 })).toBeVisible();
    // the carton label is a scan: a hand scanner (Zebra DataWedge) types the code and Enter, which saves it at once
    const label = item(page, 'carton\\.1\\.carton-label');
    const answers: string[] = [];
    page.on('request', (request) => {
        if (request.method() === 'POST' && request.url().endsWith('/answer-item'))
            answers.push(request.postData() ?? '');
    });
    await label.getByRole('textbox', { name: 'Carton label' }).click();
    await page.keyboard.type('C-1');
    await page.keyboard.press('Enter');
    await expect(label.getByText('✓ C-1')).toBeVisible();
    // one scan, one answer: the Enter that ends it saves once
    expect(answers.filter((body) => body.includes('"C-1"'))).toHaveLength(1);
    await typeAnswer(page, 'carton\\.2\\.carton-label', 'C-2');
    await choose(page, 'carton\\.1\\.condition-of-the-goods', 'as new');
    // a used carton deviates: a note, then the questions below it for that carton only
    const second = item(page, 'carton\\.2\\.condition-of-the-goods');
    await second.getByRole('button', { name: 'used', exact: true }).click();
    await second.getByLabel('Note').fill('Worn, tags removed.');
    await second.getByRole('button', { name: 'Save' }).click();
    await choose(page, 'carton\\.2\\.sorted-to', 'B-stock');
    await expect(item(page, 'carton\\.1\\.sorted-to')).toHaveCount(0);
    await tick(page, 'carton\\.2\\.photo-of-the-goods-taken');

    // transport damage: a whole section shows, with photos the worker adds
    await expect(page.getByRole('heading', { name: 'Transport damage' })).toHaveCount(0);
    await item(page, 'damage-from-the-transport').getByRole('button', { name: 'Yes', exact: true }).click();
    await item(page, 'damage-from-the-transport').getByLabel('Note').fill('Two cartons crushed.');
    await item(page, 'damage-from-the-transport').getByRole('button', { name: 'Save' }).click();
    await expect(page.getByRole('heading', { name: 'Transport damage', level: 2 })).toBeVisible();
    await typeAnswer(page, 'carrier', 'Nordhafen Logistik');
    // photos: the question takes 1 to 10; the run can't complete without one
    const photos = item(page, 'photos-of-the-damage');
    await expect(photos.getByText('0 taken, 1 to 10 needed')).toBeVisible();
    await photos.screenshot({ path: 'test-results/phone-photo-card.png' });
    for (const [index, file] of ['damage-1.jpg', 'damage-2.jpg'].entries()) {
        const chooser = page.waitForEvent('filechooser');
        await photos.getByRole('button', { name: 'Choose photo' }).click();
        await (await chooser).setFiles(`e2e/fixtures/${file}`);
        await expect(photos.getByText(`${index + 1} taken, 1 to 10 needed`)).toBeVisible();
    }
    // the photo shows through its signed link: the image loaded, it is not just its text
    const secondPhoto = photos.getByRole('img', { name: /Photos of the damage, photo 2/ });
    await expect(secondPhoto).toBeVisible();
    await expect.poll(() => secondPhoto.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBe(640);
    // a photo removed is gone from the run
    await photos.getByRole('button', { name: 'Remove' }).first().click();
    await giveReason(page, 'Blurred');
    await expect(photos.getByText('1 taken, 1 to 10 needed')).toBeVisible();
    await typeAnswer(page, 'what-the-photos-show', 'Crushed carton C-2');
    await tick(page, 'returns-booked-in-the-wms');
    await page.screenshot({ path: 'test-results/phone-repeat.png', fullPage: true });

    await complete(page);
    await expect(page.getByText('Completed. The checklist is saved.').first()).toBeVisible();
    await expect(page.getByText('Carton 2', { exact: true })).toBeVisible();
    await expect(page.getByText('Crushed carton C-2').first()).toBeVisible();
    // the audit trail: every step, the photo removed with its reason
    const trail = page.getByRole('region', { name: 'Audit trail' });
    await expect(trail.getByText('Photo removed: Photos of the damage')).toBeVisible();
    await expect(trail.getByText('Reason: Blurred')).toBeVisible();
    await expect(trail.getByText(/^Completed/)).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-repeat-completed.png', fullPage: true });
    const download = page.waitForEvent('download');
    await page.getByRole('link', { name: 'Download PDF' }).click();
    await (await download).saveAs('test-results/returns.pdf');
    const withChanges = page.waitForEvent('download');
    await page.getByRole('link', { name: 'PDF with audit trail' }).click();
    expect((await withChanges).suggestedFilename()).toMatch(/-with-audit-trail\.pdf$/);
    await (await withChanges).saveAs('test-results/returns-with-audit-trail.pdf');
});

test('the report shows the summary before the run is completed, and after', async ({ page }) => {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('Put-away');
    await page.getByRole('button', { name: /Put-away – dock to rack/ }).click();
    await page.getByLabel('Delivery note or reference').fill('PA-E2E-1');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await typeAnswer(page, 'pallets-to-put-away', '2');
    const at = (key: string) => page.locator(`[id="item-pallet.${key}"]`);
    const give = async (key: string, value: string, note?: string): Promise<void> => {
        await at(key).getByRole('textbox').first().fill(value);
        if (note) await at(key).getByLabel('Note').fill(note);
        await at(key).getByRole('button', { name: 'Save' }).click();
        await expect(at(key).getByText(`✓ ${value}`)).toBeVisible();
    };
    for (const [pallet, weight, temperature] of [
        ['1', '400.5', '3.5'],
        ['2', '320', '8'],
    ] as const) {
        await give(`${pallet}.dock-scan`, `P-${pallet}`);
        await give(`${pallet}.weight`, weight);
        await give(`${pallet}.temperature`, temperature, temperature === '8' ? 'Door stood open' : undefined);
        // so that the time between the scans is more than nothing
        await page.waitForTimeout(1100);
        await give(`${pallet}.rack-scan`, `P-${pallet}`);
    }

    await page.getByRole('button', { name: 'Complete the checklist' }).click();
    const summary = page.getByRole('region', { name: 'Summary' });
    const line = (label: string) => summary.locator('.line').filter({ has: page.getByText(label, { exact: true }) });
    await expect(line('Pallets')).toContainText('2');
    await expect(line('Total weight')).toContainText('720.5 kg');
    await expect(line('Lowest temperature')).toContainText('3.5 °C');
    await expect(line('Highest temperature')).toContainText('8 °C');
    await expect(line('Deviations')).toContainText('1');
    await expect(line('Dock to rack')).toContainText(/Pallet 1: [1-9]\d* s\s*Pallet 2: [1-9]\d* s/);
    await expect(page.getByText('Door stood open')).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-review.png', fullPage: true });
    const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(axe.violations.map((v) => `${v.id}: ${v.nodes[0]?.target.join(' ') ?? ''}`)).toEqual([]);

    // back, a change, and the summary follows
    await page.getByRole('button', { name: 'Back to the questions' }).click();
    await at('2.weight').getByRole('textbox').first().fill('300');
    await at('2.weight').getByRole('button', { name: 'Save' }).click();
    await giveReason(page, 'Read the wrong scale');
    await expect(at('2.weight').getByText('✓ 300 kg')).toBeVisible();
    await complete(page);
    await expect(page.getByText('Completed. The checklist is saved.').first()).toBeVisible();
    await expect(line('Total weight')).toContainText('700.5 kg');
    const download = page.waitForEvent('download');
    await page.getByRole('link', { name: 'Download PDF' }).click();
    await (await download).saveAs('test-results/put-away.pdf');
});
