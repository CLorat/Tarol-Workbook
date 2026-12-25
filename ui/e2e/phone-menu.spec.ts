// The menu on a phone (AppShell's since Tarol 0.8.0-beta.6, W-40): the header stays at the top with the button that opens it.
import AxeBuilder from '@axe-core/playwright';
import { devices, expect, test } from '@playwright/test';

const pixel = devices['Pixel 7'];
test.use({
    viewport: pixel.viewport,
    userAgent: pixel.userAgent,
    deviceScaleFactor: pixel.deviceScaleFactor,
    isMobile: pixel.isMobile,
    hasTouch: pixel.hasTouch,
});

test('the header’s button opens the whole menu, and a choice closes it', async ({ page }) => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Start a checklist', level: 1 })).toBeVisible();
    const button = page.getByRole('banner').getByRole('button', { name: 'Menu' });
    await expect(button).toBeInViewport();
    await page.screenshot({ path: 'test-results/phone-header.png' });
    await button.click();
    const menu = page.locator('dialog.t-shell-menu');
    await expect(menu).toBeVisible();
    // the logo heads it, and it covers the page
    await expect(menu.getByRole('link', { name: 'Workbook', exact: true })).toBeVisible();
    expect((await menu.boundingBox())?.width).toBe(page.viewportSize()?.width);
    await page.screenshot({ path: 'test-results/phone-menu.png', animations: 'disabled' });
    const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(axe.violations.map((v) => `${v.id}: ${v.nodes[0]?.target.join(' ') ?? ''}`)).toEqual([]);
    await menu.getByRole('link', { name: 'Value lists' }).click();
    await expect(menu).toBeHidden();
    await expect(page.getByRole('heading', { name: 'Value lists', level: 1 })).toBeVisible();
});

test('the run’s head stays below the header while the checklist scrolls', async ({ page }) => {
    await page.goto('/');
    await page.getByRole('link', { name: /MÜ-88213/ }).click();
    const title = page.getByRole('heading', { name: /Müller GmbH/, level: 1 });
    await expect(title).toBeVisible();
    await page.evaluate(() => {
        scrollTo(0, 900);
    });
    await expect.poll(() => page.evaluate(() => scrollY)).toBeGreaterThan(300);
    const header = await page.getByRole('banner').first().boundingBox();
    const run = await title.boundingBox();
    expect(header?.y).toBe(0);
    expect(run?.y).toBeGreaterThanOrEqual((header?.y ?? 0) + (header?.height ?? 0));
    await page.screenshot({ path: 'test-results/phone-run-scrolled.png' });
});
