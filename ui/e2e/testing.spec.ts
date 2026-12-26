// Test runs and the release (W-45), each step by the person it belongs to (X-Dev-User and X-Dev-Roles, Development only): IT says
// how many test runs a version needs, a worker tries the version out on the phone, the worker can't release it even as an
// admin, somebody else reads the test run and releases, and only then do workers get the version.
import AxeBuilder from '@axe-core/playwright';
import { devices, expect, test, type Browser, type Page } from '@playwright/test';

const title = 'Inbound – E2E test runs';

async function as(
    browser: Browser,
    user: string,
    roles: string,
    phone = false,
    more: Record<string, string> = {},
): Promise<Page> {
    const context = await browser.newContext({
        ...(phone ? devices['Pixel 7'] : { viewport: { width: 1440, height: 900 } }),
        baseURL: 'http://127.0.0.1:5174',
        extraHTTPHeaders: { 'X-Dev-User': user, 'X-Dev-Roles': roles, ...more },
    });
    return context.newPage();
}

async function accessible(page: Page): Promise<void> {
    expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
}

test('a version is tested by one person and released by another', async ({ browser }) => {
    const it = await as(browser, 'ida', 'it');
    await it.goto('/');
    await expect(it.getByRole('heading', { name: 'Test runs needed' })).toBeVisible();
    await it.getByLabel('Test runs before a release').fill('0');
    await expect(it.getByRole('button', { name: 'Save' })).toBeDisabled();
    await it.getByLabel('Test runs before a release').fill('1');
    await it.getByRole('button', { name: 'Save' }).click();
    await expect(it.getByText('Saved.')).toBeVisible();
    await accessible(it);
    await it.screenshot({ path: 'test-results/test-policy.png' });

    const admin = await as(browser, 'ada', 'admin');
    await admin.goto('/#/checklists');
    await admin.getByRole('button', { name: 'New checklist' }).click();
    await admin.getByRole('dialog').getByLabel('Title').fill(title);
    await admin.getByRole('dialog').getByRole('button', { name: 'New checklist' }).click();
    await admin.getByRole('link', { name: 'Edit the checklist text' }).click();
    await admin
        .getByLabel('Checklist text')
        .fill('# Arrival\nWeight: number kg 0..100\nSummary:\n  Total weight: sum of Weight\n');
    await admin.getByRole('button', { name: 'Release version 1 for testing' }).click();
    await admin.getByRole('link', { name: 'Version 1 is in test' }).click();
    await expect(admin.getByText('0 of 1 test runs completed')).toBeVisible();
    await expect(admin.getByRole('button', { name: 'Release version 1' })).toBeDisabled();
    const releasePage = admin.url();

    const worker = await as(browser, 'kim', 'worker,admin', true);
    await worker.goto('/#/start');
    await worker.getByLabel('Find a checklist').fill('E2E test runs');
    await worker.getByRole('button', { name: new RegExp(`TEST ${title}`) }).click();
    await expect(worker.getByText('Test run: tries out a new version, no record of a delivery.')).toBeVisible();
    await worker.getByLabel('Delivery note or reference').fill('TEST-1');
    await worker.getByLabel('Your name').fill('Kim Berger');
    await worker.getByRole('button', { name: 'Start test run' }).click();
    await expect(worker.getByText('TEST RUN – no record of a delivery')).toBeVisible();
    await worker.locator('#item-weight').getByRole('textbox').fill('42');
    await worker.locator('#item-weight').getByRole('button', { name: 'Save' }).click();
    await expect(worker.locator('#item-weight').getByText('✓ 42')).toBeVisible();
    await accessible(worker);
    await worker.screenshot({ path: 'test-results/phone-test-run.png' });
    await worker.getByRole('button', { name: 'Complete the checklist' }).click();
    await worker.getByRole('button', { name: 'Complete now' }).click();
    await expect(worker.getByText('Completed', { exact: false }).first()).toBeVisible();

    // kim is an admin too, and is told why the release is somebody else's
    await expect(async () => {
        await worker.goto(releasePage);
        await worker.reload();
        await expect(worker.getByText('1 of 1 test runs completed')).toBeVisible({ timeout: 1000 });
    }).toPass();
    await expect(
        worker.getByText('You took part in a test run of this version; somebody else has to release it.'),
    ).toBeVisible();
    await expect(worker.getByRole('button', { name: 'Release version 1' })).toBeDisabled();

    // IT lets testers release (W-46): kim could now; off again, it is somebody else's
    const box = it.getByLabel('Whoever tested a version may release it');
    for (const [on, state] of [
        [true, 'enabled'],
        [false, 'disabled'],
    ] as const) {
        await box.setChecked(on);
        await it.getByRole('button', { name: 'Save' }).click();
        await expect(it.getByRole('button', { name: 'Save' })).toBeDisabled();
        await accessible(it);
        if (on) await it.screenshot({ path: 'test-results/test-policy-testers.png' });
        await worker.reload();
        const release = worker.getByRole('button', { name: 'Release version 1' });
        await (state === 'enabled' ? expect(release).toBeEnabled() : expect(release).toBeDisabled());
    }

    // ada sees the test run, its summary and its answers, then releases
    await admin.reload();
    await expect(admin.getByRole('heading', { name: 'TEST-1' })).toBeVisible();
    await expect(admin.getByText('42 kg').first()).toBeVisible();
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/release.png', fullPage: true });
    await admin.getByRole('button', { name: 'Release version 1' }).click();
    await expect(admin.getByText('Version 1 is released: workers fill it in from now on.')).toBeVisible();
    await admin.screenshot({ path: 'test-results/released-detail.png', fullPage: true });

    // now it is a checklist to work with, and nothing to test
    await worker.goto('/#/start');
    await worker.getByLabel('Find a checklist').fill('E2E test runs');
    await expect(worker.getByRole('button', { name: new RegExp(title) })).toHaveCount(1);
    await expect(worker.getByRole('button', { name: new RegExp(`TEST ${title}`) })).toHaveCount(0);

    // the test run is not among the completed deliveries
    await admin.goto('/#/runs');
    await admin
        .getByRole('link', { name: 'Test runs' })
        .or(admin.getByRole('tab', { name: 'Test runs' }))
        .first()
        .click();
    await expect(admin.getByText('TEST-1')).toBeVisible();
    await admin.screenshot({ path: 'test-results/runs-tests.png' });
});

// W-47: whoever signed in without a second factor confirms the release with a code by e-mail, and IT sets the mail server in the app
test('a release is confirmed with a code from an e-mail', async ({ browser }) => {
    const mail = async (to: string): Promise<string> => {
        const answer = await fetch(`http://127.0.0.1:5026/last?to=${to}`);
        return answer.ok ? answer.text() : '';
    };
    const it = await as(browser, 'ida', 'it', false, { 'X-Dev-Email': 'ida@example.com' });
    await it.goto('/');
    await it.getByRole('link', { name: 'Technical settings' }).click();
    await expect(it.getByRole('heading', { name: 'Technical settings' })).toBeVisible();
    const server = it
        .getByRole('group', { name: 'E-mail server' })
        .or(it.locator('form', { hasText: 'STARTTLS' }))
        .first();
    await server.getByLabel('Server', { exact: true }).fill('127.0.0.1');
    await server.getByLabel('Port').fill('5025');
    await server.getByLabel('Encrypted (STARTTLS)').uncheck();
    await server.getByLabel("Sender's address").fill('workbook@example.com');
    await it.screenshot({ path: 'test-results/technical-settings.png', fullPage: true });
    await server.getByRole('button', { name: 'Save' }).click();
    await it.getByRole('button', { name: 'Send a test e-mail' }).click();
    await expect(it.getByText('The test e-mail was sent to your address.')).toBeVisible();
    expect(await mail('ida@example.com')).not.toBe('');
    await accessible(it);

    // a version in test with one completed test run, made over the API as the test above does it by hand
    const api = async (user: string, roles: string, path: string, data: object): Promise<string> => {
        const answer = await it.request.post(path, {
            data,
            headers: { 'X-Dev-User': user, 'X-Dev-Roles': roles, 'X-Dev-Name': user === 'kim' ? 'Kim Berger' : user },
        });
        expect(answer.ok(), `${path}: ${await answer.text()}`).toBe(true);
        return answer.status() === 201 ? ((await answer.json()) as { id: string }).id : '';
    };
    await api('ida', 'it', '/api/test-policies/set-required-test-runs', { requiredTestRuns: 1 });
    const checklist = await api('ada', 'admin', '/api/checklists', {
        title: 'Inbound – E2E code',
        customer: null,
        description: null,
    });
    await api('ada', 'admin', `/api/checklists/${checklist}/save-draft`, { draft: 'Plate: text' });
    await api('ada', 'admin', `/api/checklists/${checklist}/release-for-testing`, {});
    const run = await api('kim', 'worker', '/api/runs/test', { checklist, reference: 'CODE-1', performedBy: 'Kim' });
    await api('kim', 'worker', `/api/runs/${run}/answer-item`, {
        item: 'plate',
        value: 'HH-1',
        note: null,
        reason: null,
    });
    await api('kim', 'worker', `/api/runs/${run}/complete-run`, {});

    const admin = await as(browser, 'ada', 'admin', false, {
        'X-Dev-Factors': 'none',
        'X-Dev-Email': 'ada@example.com',
        'X-Dev-Name': 'Ada Lovelace',
    });
    const release = admin.getByRole('button', { name: 'Release version 1' });
    await expect(async () => {
        await admin.goto(`/#/checklists/${checklist}/release`);
        await admin.reload();
        await expect(release).toBeEnabled({ timeout: 1000 });
    }).toPass();
    await release.click();
    await expect(admin.getByText('This step needs a sign-in with a second factor.')).toBeVisible();
    await admin.getByRole('button', { name: 'Send a code by e-mail' }).click();
    const field = admin.getByLabel('Code from the e-mail');
    await expect(field).toBeVisible();
    await accessible(admin);
    await admin.screenshot({ path: 'test-results/release-code.png', fullPage: true });

    const code = /\b\d{6}\b/.exec(await mail('ada@example.com'))?.[0] ?? '';
    await field.fill(code === '000000' ? '000001' : '000000');
    await release.click();
    await expect(admin.getByText('The code is wrong or expired.')).toBeVisible();
    await field.fill(code);
    await release.click();
    await expect(admin.getByText('Version 1 is released: workers fill it in from now on.')).toBeVisible();

    // the record and the trail name people, not their ids
    await expect(admin.getByText('Ada Lovelace').first()).toBeVisible();
    await admin.goto(`/#/runs/${run}`);
    await expect(admin.getByText('Kim Berger').first()).toBeVisible();
    await admin.goto(`/#/runs/${run}/fill`);
    await expect(admin.locator('.trail').getByText('Kim Berger').first()).toBeVisible();
    await admin.screenshot({ path: 'test-results/names.png', fullPage: true });
});
