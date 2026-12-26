// W-47: a checklist's page says who changed it and whether through an AI assistant. The checklist is created over /mcp, as
// Claude does it, and renamed in the app.
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

const title = 'Inbound – E2E by an assistant';

test('the history tells a change through an assistant from one in the app', async ({ browser }) => {
    const context = await browser.newContext({
        baseURL: 'http://127.0.0.1:5174',
        viewport: { width: 1440, height: 900 },
        extraHTTPHeaders: { 'X-Dev-User': 'ada', 'X-Dev-Roles': 'admin' },
    });
    const page = await context.newPage();
    const created = await context.request.post('http://127.0.0.1:5080/mcp', {
        headers: { accept: 'application/json, text/event-stream' },
        data: {
            jsonrpc: '2.0',
            id: 1,
            method: 'tools/call',
            params: { name: 'create_checklist', arguments: { title, text: 'Seal: text\n', customer: 'Müller GmbH' } },
        },
    });
    const id = /checklists\/([0-9a-f-]{36})\/edit/.exec(await created.text())?.[1];
    expect(id).toBeDefined();

    await page.goto(`/#/checklists/${id ?? ''}`);
    const changes = page.getByRole('region', { name: 'Change history' }).getByRole('listitem');
    await expect(changes).toHaveCount(2);
    await expect(changes.nth(0)).toContainText('Draft saved');
    await expect(changes.nth(1)).toContainText('Created');
    await expect(changes.nth(1)).toContainText('ada via an AI assistant, ');
    await expect(changes.nth(1)).toContainText('Customer: Müller GmbH');

    // renamed in the app: the history follows without a reload, and nothing says "via"
    await page.getByRole('button', { name: 'Actions' }).click();
    await page.getByRole('menuitem', { name: 'Rename' }).click();
    const dialog = page.getByRole('dialog', { name: 'Rename' });
    await dialog.getByLabel('Title').fill(`${title}, renamed`);
    await dialog.getByRole('button', { name: 'Rename' }).click();
    await expect(changes).toHaveCount(3);
    await expect(changes.nth(0)).toContainText('Renamed');
    await expect(changes.nth(0)).toContainText(`Title: ${title} → ${title}, renamed`);
    await expect(changes.nth(0)).not.toContainText('via');
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

    // with the assistant's client id in the host's settings it has its name (Development's requests carry no client id)
    await page.route('**/api/assistants', (route) => route.fulfill({ json: [{ client: 'mcp', name: 'Claude' }] }));
    await page.reload();
    await expect(changes.nth(2)).toContainText(/ada via Claude, \d{4}-\d{2}-\d{2}, \d{2}:\d{2}/);
    await page.screenshot({ path: 'test-results/history.png' });

    // the example data, and a worker, who has no history to read
    await page.goto('/#/checklists');
    await page.getByRole('link', { name: 'Inbound – standard' }).click();
    await expect(changes.last()).toContainText('Example data, ');
    await context.setExtraHTTPHeaders({ 'X-Dev-User': 'kim', 'X-Dev-Roles': 'worker' });
    await page.goto(`/#/checklists/${id ?? ''}`);
    await page.reload();
    await expect(page.getByRole('heading', { name: `${title}, renamed` }).first()).toBeVisible();
    await expect(page.getByRole('region', { name: 'Change history' })).toHaveCount(0);
    await context.close();
});
