// A stand-in for an OpenAI-compatible chat completions endpoint (Azure AI Foundry's v1 API), for the editor's Write with AI in
// the end-to-end tests: it answers every request with the same checklist, and refuses a request without the test key.
import { createServer } from 'node:http';

const checklist = [
    '# Arrival',
    'Truck licence plate: text',
    'Seal intact: yes / no, expect yes',
    '  If no:',
    '    Shift lead informed',
    'Pallets received: count 1..40',
    'For each pallet:',
    '  Pallet label: text',
].join('\n');

createServer((request, response) => {
    const ok = request.method === 'POST' && request.url === '/openai/v1/chat/completions';
    const authorized = request.headers.authorization === 'Bearer e2e-key';
    request.resume();
    request.on('end', () => {
        response.writeHead(!ok ? 404 : authorized ? 200 : 401, { 'Content-Type': 'application/json' });
        response.end(
            JSON.stringify(
                ok && authorized
                    ? {
                          choices: [
                              { message: { role: 'assistant', content: `\`\`\`checklist\n${checklist}\n\`\`\`` } },
                          ],
                      }
                    : { error: 'refused' },
            ),
        );
    });
}).listen(5099, '127.0.0.1');
