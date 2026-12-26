// A stand-in for the warehouse's mail server, for the release's code by e-mail (W-47): it takes every message on loopback (SMTP,
// no TLS, no sign-in) and shows the last one to an address on /last?to=…, for the test to read the code from.
import { createServer as createWebServer } from 'node:http';
import { createServer } from 'node:net';

const last = new Map<string, string>();

createServer((socket) => {
    let buffer = '';
    let to = '';
    let message: string[] | undefined;
    const say = (line: string): void => void socket.write(`${line}\r\n`);
    socket.setEncoding('utf8');
    socket.on('error', () => socket.destroy());
    socket.on('data', (chunk: string) => {
        buffer += chunk;
        for (let end = buffer.indexOf('\r\n'); end >= 0; end = buffer.indexOf('\r\n')) {
            const line = buffer.slice(0, end);
            buffer = buffer.slice(end + 2);
            if (message) {
                if (line === '.') {
                    last.set(to, message.join('\n'));
                    message = undefined;
                    say('250 kept');
                } else message.push(line);
            } else if (/^RCPT TO:/i.test(line)) {
                to = /<(.+)>/.exec(line)?.[1] ?? '';
                say('250 ok');
            } else if (/^DATA/i.test(line)) {
                message = [];
                say('354 go on');
            } else if (/^QUIT/i.test(line)) {
                say('221 bye');
                socket.end();
            } else say('250 ok');
        }
    });
    say('220 fake-mail');
}).listen(5025, '127.0.0.1');

createWebServer((request, response) => {
    const mail = last.get(new URL(request.url ?? '/', 'http://localhost').searchParams.get('to') ?? '');
    response.writeHead(mail === undefined ? 404 : 200, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end(mail ?? '');
}).listen(5026, '127.0.0.1');
