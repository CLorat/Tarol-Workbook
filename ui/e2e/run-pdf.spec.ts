// A run's page on a laptop: its PDF links ask the operation PrintRun with the typed client and save the file it answers (W-30).
import { expect, test } from '@playwright/test';

test("a run's page downloads its PDF with the audit trail", async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto('/#/runs');
    await page
        .getByRole('row', { name: /TO-2026-0815/ })
        .getByRole('link')
        .first()
        .click();
    const download = page.waitForEvent('download');
    await page.getByRole('link', { name: 'PDF with audit trail' }).click();
    expect((await download).suggestedFilename()).toBe('to-2026-0815-outbound-loading-a-truck-with-audit-trail.pdf');
    await page.screenshot({ path: 'test-results/run-detail.png' });
});
