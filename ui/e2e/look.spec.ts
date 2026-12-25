// The app's logo: at the head of the menu, open and closed, and as the icon a phone puts on its home screen.
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

test('the logo heads the menu and leads to the start page', async ({ page }) => {
    await page.goto('/#/value-lists');
    const brand = page.getByRole('link', { name: 'Workbook', exact: true });
    await expect(brand).toBeVisible();
    // a missing file would leave an image without a size
    expect(await brand.locator('img').evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
    await brand.click();
    await expect(page.getByRole('heading', { name: 'Start a checklist', level: 1 })).toBeVisible();
    await page.screenshot({ path: 'test-results/start.png' });
    const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(axe.violations.map((v) => `${v.id}: ${v.nodes[0]?.target.join(' ') ?? ''}`)).toEqual([]);
    await page.getByRole('button', { name: 'Menu' }).click();
    await expect(brand).toBeVisible();
    await page.screenshot({ path: 'test-results/start-menu-closed.png' });
});

test('every icon the page and its manifest name is an image', async ({ page, request }) => {
    await page.goto('/');
    const linked = await page
        .locator('link[rel~="icon"], link[rel="apple-touch-icon"]')
        .evaluateAll((links) => links.map((link) => (link as HTMLLinkElement).href));
    const manifestUrl = await page.locator('link[rel="manifest"]').evaluate((link) => (link as HTMLLinkElement).href);
    const manifest = (await (await request.get(manifestUrl)).json()) as { icons: { src: string }[] };
    const icons = [...linked, ...manifest.icons.map((icon) => new URL(icon.src, manifestUrl).href)];
    expect(icons).toHaveLength(6);
    // a missing file is answered with the app's page, so the status alone proves nothing
    for (const icon of icons) {
        expect((await request.get(icon)).headers()['content-type'], icon).toMatch(/^image\//);
    }
});
