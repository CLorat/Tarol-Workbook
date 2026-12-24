// A caller without the grant learns nothing about an entry's input: Tarol checks the grant before it reads the request
// (0.8.0-beta.2; WS-26). Until then a worker's broken body to the admin's preview answered 400 with the field errors, and
// only a valid one 403. Sent straight to the host; in Development X-Dev-Roles asks for a role (WorkbookSignIn).
import { expect, test } from '@playwright/test';

const host = 'http://127.0.0.1:5080';
const worker = { 'X-Dev-Roles': 'worker' };
const admin = { 'X-Dev-Roles': 'admin' };

test('a worker is refused by the admin’s preview before its input is read', async ({ request }) => {
    const broken = await request.post(`${host}/api/checklist-preview`, { headers: worker, data: { source: 7 } });
    expect(broken.status(), await broken.text()).toBe(403);
    expect(((await broken.json()) as { code: string }).code).toBe('Auth.Forbidden');
    const valid = await request.post(`${host}/api/checklist-preview`, {
        headers: worker,
        data: { source: 'A: text\n' },
    });
    expect(valid.status(), await valid.text()).toBe(403);
    // the admin's broken body is still told what is wrong with it
    const told = await request.post(`${host}/api/checklist-preview`, { headers: admin, data: { source: 7 } });
    expect(told.status(), await told.text()).toBe(400);
});

test('a worker is refused by an admin’s change before its input is read', async ({ request }) => {
    const broken = await request.post(`${host}/api/checklists`, { headers: worker, data: { title: 7 } });
    expect(broken.status(), await broken.text()).toBe(403);
    const told = await request.post(`${host}/api/checklists`, { headers: admin, data: { title: 7 } });
    expect(told.status(), await told.text()).toBe(400);
});
