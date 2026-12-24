// A checklist may hold 100,000 characters (ChecklistSource), and every way it travels must carry that many: saving the draft,
// the editor's preview and the AI's draft. Multi-byte characters (€ is 3 bytes in UTF-8) and JSON escaping (" and \ take 2)
// make the body far larger than the number of characters. Sent straight to the host, not through the dev server.
import { expect, test } from '@playwright/test';

const host = 'http://127.0.0.1:5080';
const longest = 100_000;

// a valid checklist cut to the number of characters: questions with umlauts and euro signs, each with a note that holds
// quotes and backslashes (JSON escapes them)
function checklist(length: number): string {
    let text = '# Prüfung\n';
    for (let n = 1; text.length < length; n++)
        text += `Prüfung ${n} „Ü“ ${'€'.repeat(20)}: text\n  > "Hinweis" \\ ${'€'.repeat(20)}\n`;
    return text.slice(0, length);
}

test('a checklist of 100,000 characters is saved as a draft', async ({ request }) => {
    const source = checklist(longest);
    expect(source.length).toBe(longest);
    const body = JSON.stringify({ draft: source });
    // more than three times Tarol's default body limit of 64 KiB
    expect(new TextEncoder().encode(body).length).toBeGreaterThan(3 * 64 * 1024);

    const created = await request.post(`${host}/api/checklists`, {
        data: { title: 'Longest checklist', customer: null, description: null },
    });
    expect(created.status()).toBe(201);
    const { id } = (await created.json()) as { id: string };

    const saved = await request.post(`${host}/api/checklists/${id}/save-draft`, {
        headers: { 'content-type': 'application/json' },
        data: body,
    });
    expect(saved.status(), await saved.text()).toBe(204);
    const details = await request.get(`${host}/api/checklists/${id}`);
    expect(((await details.json()) as { draft: string }).draft).toBe(source);
});

test('a checklist of 100,000 characters is previewed', async ({ request }) => {
    const preview = await request.post(`${host}/api/checklist-preview`, { data: { source: checklist(longest) } });
    expect(preview.status(), await preview.text()).toBe(200);
    expect(((await preview.json()) as { itemCount: number }).itemCount).toBeGreaterThan(1000);
});

test('a checklist of 100,000 characters is sent to the AI', async ({ request }) => {
    const draft = await request.post(`${host}/api/checklist-draft`, {
        data: { request: 'Add a seal check', source: checklist(longest) },
    });
    expect(draft.status(), await draft.text()).toBe(200);
});

test('one character more is refused as too long, not as too large', async ({ request }) => {
    const created = await request.post(`${host}/api/checklists`, {
        data: { title: 'Too long checklist', customer: null, description: null },
    });
    const { id } = (await created.json()) as { id: string };

    const saved = await request.post(`${host}/api/checklists/${id}/save-draft`, {
        data: { draft: checklist(longest + 1) },
    });
    expect(saved.status()).toBe(400);
    const preview = await request.post(`${host}/api/checklist-preview`, { data: { source: checklist(longest + 1) } });
    expect(preview.status()).toBe(400);
});
