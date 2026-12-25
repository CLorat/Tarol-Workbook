// A phone that loses its network in the warehouse (W-35): the answers given meanwhile are kept on the phone, show as
// waiting, and are sent when the network is back; what the server then refuses shows at its question. On the seeded backend.
import { devices, expect, test, type APIRequestContext, type Page } from '@playwright/test';

const pixel = devices['Pixel 7'];
test.use({
    viewport: pixel.viewport,
    userAgent: pixel.userAgent,
    deviceScaleFactor: pixel.deviceScaleFactor,
    isMobile: pixel.isMobile,
    hasTouch: pixel.hasTouch,
});

const item = (page: Page, key: string) => page.locator(`#item-${key}`);
const kept = 'Kept on this phone, waiting to send';

// starts "Inbound – standard" and gives the run's id
async function start(page: Page, reference: string): Promise<string> {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('standard');
    await page.getByRole('button', { name: /Inbound – standard/ }).click();
    await page.getByLabel('Delivery note or reference').fill(reference);
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await expect(page.getByRole('heading', { name: 'Inbound – standard', level: 1 })).toBeVisible();
    await page.waitForURL(/#\/runs\/[^/]+\/fill/);
    return /#\/runs\/([^/]+)\/fill/.exec(page.url())?.[1] ?? '';
}

async function typeAnswer(page: Page, key: string, value: string): Promise<void> {
    await item(page, key).getByRole('textbox').first().fill(value);
    await item(page, key).getByRole('button', { name: 'Save' }).click();
    await expect(item(page, key).getByText(`✓ ${value}`)).toBeVisible();
}

// the run's answers as the server has them
async function saved(request: APIRequestContext, run: string): Promise<Record<string, string>> {
    const response = await request.get(`http://127.0.0.1:5080/api/runs/${run}`);
    expect(response.status()).toBe(200);
    const body = (await response.json()) as { answers: { item: string; value: string }[] };
    return Object.fromEntries(body.answers.map((a) => [a.item, a.value]));
}

test('answers given without a network wait on the phone, are sent when it is back, and a refusal shows', async ({
    page,
    context,
    request,
}) => {
    const run = await start(page, 'LS-2026-00035');
    await typeAnswer(page, 'delivery-note-number', 'LS-2026-00035');
    await expect(page.getByText('1 of 10 answered')).toBeVisible();

    await context.setOffline(true);
    await expect(
        page.getByText('No connection. Answers are kept on this phone and sent when it is back.'),
    ).toBeVisible();
    await typeAnswer(page, 'pallets-as-per-delivery-note', '12');
    await expect(item(page, 'pallets-as-per-delivery-note').locator('xpath=..').getByText(kept)).toBeVisible();
    await typeAnswer(page, 'truck-licence-plate', 'HH-AB 123');
    await item(page, 'load-secured').getByRole('button', { name: 'Yes', exact: true }).click();
    await expect(item(page, 'load-secured').getByRole('button', { name: 'Yes', exact: true })).toHaveAttribute(
        'aria-pressed',
        'true',
    );
    // they count as given, and nothing of them has reached the server
    await expect(page.getByText('Waiting to send: 3')).toBeVisible();
    await expect(page.getByText('4 of 10 answered')).toBeVisible();
    await expect(page.getByText(kept)).toHaveCount(3);
    await expect(page.getByText('Complete it once everything is sent.')).toBeVisible();
    await page.screenshot({ path: 'test-results/phone-offline-waiting.png', fullPage: true });
    expect(await saved(request, run)).toEqual({ 'delivery-note-number': 'LS-2026-00035' });

    // meanwhile a colleague's phone answers one of the questions: the server will refuse this phone's answer, as changing a
    // saved answer needs a reason
    const colleague = await request.post(`http://127.0.0.1:5080/api/runs/${run}/answer-item`, {
        headers: { 'idempotency-key': crypto.randomUUID() },
        data: { item: 'truck-licence-plate', value: 'HH-ZZ 999', note: null, reason: null },
    });
    expect(colleague.status()).toBeLessThan(300);

    await context.setOffline(false);
    await expect(page.getByText('Waiting to send: 3')).toHaveCount(0);
    await expect(page.getByText(kept)).toHaveCount(0);
    await expect(page.getByText('No connection.', { exact: false })).toHaveCount(0);
    // the server decided: two are saved (the refusal didn't hold up the one after it), one is not and says why
    expect(await saved(request, run)).toEqual({
        'delivery-note-number': 'LS-2026-00035',
        'pallets-as-per-delivery-note': '12',
        'truck-licence-plate': 'HH-ZZ 999',
        'load-secured': 'yes',
    });
    const refusal = item(page, 'truck-licence-plate').locator('xpath=..').getByRole('alert');
    await expect(refusal).toContainText('Not saved: HH-AB 123. The answer was saved already: say why it changes.');
    await expect(item(page, 'truck-licence-plate').getByText('✓ HH-ZZ 999')).toBeVisible();
    await expect(item(page, 'pallets-as-per-delivery-note').getByText('✓ 12')).toBeVisible();
    await expect(page.getByText('Refused by the server: 1')).toBeVisible();
    await expect(
        page.getByText('Answer again what the server refused, or dismiss it, before you complete.'),
    ).toBeVisible();
    await expect(page.getByRole('button', { name: 'Complete the checklist' })).toBeDisabled();
    await page.screenshot({ path: 'test-results/phone-offline-refused.png', fullPage: true });

    await refusal.getByRole('button', { name: 'Dismiss' }).click();
    await expect(refusal).toHaveCount(0);
    await expect(page.getByText('Refused by the server: 1')).toHaveCount(0);
    await expect(page.getByText('Answer again what the server refused', { exact: false })).toHaveCount(0);
});

test('an answer the server can’t be reached for survives a reload and is sent afterwards', async ({
    page,
    request,
}) => {
    const run = await start(page, 'LS-2026-00036');
    // connected, but nothing answers (the hall's Wi-Fi without a way out)
    await page.route('**/api/runs/*/answer-item', (route) => route.abort('connectionfailed'));
    await typeAnswer(page, 'truck-licence-plate', 'HH-CD 456');
    await expect(page.getByText('Waiting to send: 1')).toBeVisible();
    expect(await saved(request, run)).toEqual({});

    // the phone's browser is closed and opened again: the answer is still there, still waiting
    await page.reload();
    await expect(item(page, 'truck-licence-plate').getByText('✓ HH-CD 456')).toBeVisible();
    await expect(page.getByText('Waiting to send: 1')).toBeVisible();
    expect(await saved(request, run)).toEqual({});

    // the worker can ask for a try; the phone also tries by itself, a few seconds after the last one failed
    await expect(page.getByRole('button', { name: 'Send now' })).toBeVisible();
    await page.unroute('**/api/runs/*/answer-item');
    await expect(page.getByText('Waiting to send: 1')).toHaveCount(0, { timeout: 15_000 });
    await expect(item(page, 'truck-licence-plate').getByText('✓ HH-CD 456')).toBeVisible();
    expect(await saved(request, run)).toEqual({ 'truck-licence-plate': 'HH-CD 456' });
});

test('an answer given while an earlier one is still on its way is sent after it, with nothing else done', async ({
    page,
    request,
}) => {
    const run = await start(page, 'LS-2026-00037');
    // a network that is slow, not gone: the first answer's request gets no answer until the test lets it through
    let through: () => void = () => undefined;
    const slow = new Promise<void>((resolve) => (through = resolve));
    const requests: string[] = [];
    await page.route('**/api/runs/*/answer-item', async (route) => {
        const body = route.request().postDataJSON() as { item: string };
        requests.push(body.item);
        if (requests.length === 1) await slow;
        await route.continue();
    });
    await typeAnswer(page, 'truck-licence-plate', 'HH-EF 789');
    // after a few seconds the worker isn't kept waiting any longer: the answer counts as kept, its request is still out
    await expect(page.getByText('Waiting to send: 1')).toBeVisible({ timeout: 10_000 });
    await typeAnswer(page, 'pallets-as-per-delivery-note', '14');
    await expect(page.getByText('Waiting to send: 2')).toBeVisible({ timeout: 10_000 });
    expect(requests).toEqual(['truck-licence-plate']);
    expect(await saved(request, run)).toEqual({});

    // the first answer arrives: the second follows by itself (no "Send now", no reload, no third answer, no online event)
    through();
    await expect(page.getByText('Waiting to send', { exact: false })).toHaveCount(0, { timeout: 4_000 });
    await expect(page.getByText(kept)).toHaveCount(0);
    expect(requests).toEqual(['truck-licence-plate', 'pallets-as-per-delivery-note']);
    expect(await saved(request, run)).toEqual({
        'truck-licence-plate': 'HH-EF 789',
        'pallets-as-per-delivery-note': '14',
    });
    await expect(item(page, 'pallets-as-per-delivery-note').getByText('✓ 14')).toBeVisible();
});

test('a photo the server can’t be reached for waits with its file, survives a reload and is sent afterwards', async ({
    page,
    request,
}) => {
    await page.goto('/');
    await page.getByLabel('Find a checklist').fill('Returns');
    await page.getByRole('button', { name: /Returns – Nordhafen Textil/ }).click();
    await page.getByLabel('Delivery note or reference').fill('RT-OFFLINE-1');
    await page.getByLabel('Your name').fill('Sam Example');
    await page.getByRole('button', { name: 'Start' }).click();
    await page.waitForURL(/#\/runs\/[^/]+\/fill/);
    const run = /#\/runs\/([^/]+)\/fill/.exec(page.url())?.[1] ?? '';
    // transport damage shows the photo question
    const damage = item(page, 'damage-from-the-transport');
    await damage.getByRole('button', { name: 'Yes', exact: true }).click();
    await damage.getByLabel('Note').fill('Two cartons crushed.');
    await damage.getByRole('button', { name: 'Save' }).click();
    const photos = item(page, 'photos-of-the-damage');
    await expect(photos.getByText('0 taken, 1 to 10 needed')).toBeVisible();

    await page.route('**/api/run-photos', (route) => route.abort('connectionfailed'));
    const chooser = page.waitForEvent('filechooser');
    await photos.getByRole('button', { name: 'Choose photo' }).click();
    await (await chooser).setFiles('e2e/fixtures/damage-1.jpg');
    const waiting = photos.locator('xpath=..').getByText('Photos kept on this phone, waiting to send: 1');
    await expect(waiting).toBeVisible();
    await expect(page.getByText('Waiting to send: 1', { exact: true })).toBeVisible();

    // the browser is closed and opened again: the photo's file was kept with it (a Blob in IndexedDB)
    await page.reload();
    await expect(waiting).toBeVisible();
    const before = await request.get(`http://127.0.0.1:5080/api/runs/${run}`);
    expect(((await before.json()) as { photos: unknown[] }).photos).toEqual([]);

    await page.unroute('**/api/run-photos');
    await expect(page.getByText('Waiting to send: 1', { exact: true })).toHaveCount(0, { timeout: 15_000 });
    await expect(waiting).toHaveCount(0);
    // the server has the picture itself: it shows through its signed link, scaled as the phone scaled it
    await expect(photos.getByText('1 taken, 1 to 10 needed')).toBeVisible();
    const shown = photos.getByRole('img', { name: /Photos of the damage, photo 1/ });
    await expect(shown).toBeVisible();
    await expect.poll(() => shown.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBe(640);
});
