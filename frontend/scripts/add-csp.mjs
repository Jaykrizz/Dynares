// Extends the Content Security Policy that Angular's autoCsp adds to a built index.html.
// Usage: node scripts/add-csp.mjs [apiOrigin]
import { readFileSync, writeFileSync } from 'node:fs';

const file = 'dist/dynares-web/browser/index.html';
const apiOrigin = process.argv[2] ?? '';
const connect = [
  "'self'",
  apiOrigin,
  'https://generativelanguage.googleapis.com',
  'https://api.openai.com',
  'https://api.groq.com',
].filter(Boolean);

const html = readFileSync(file, 'utf8');
const angularCsp = /<meta http-equiv="Content-Security-Policy" content="([^"]*)">/;
const match = html.match(angularCsp);
if (!match) {
  throw new Error('index.html has no Angular Content Security Policy.');
}

// One policy, so default-src does not block the inline loader Angular hashed.
const policy = [
  "default-src 'self'",
  match[1].replace(/;\s*$/, ''),
  "style-src 'self' 'unsafe-inline'",
  "img-src 'self' data: blob:",
  "font-src 'self' data:",
  `connect-src ${connect.join(' ')}`,
  "form-action 'self'",
].join('; ');

writeFileSync(
  file,
  html.replace(
    angularCsp,
    () =>
      `<meta http-equiv="Content-Security-Policy" content="${policy}"><meta name="referrer" content="no-referrer">`,
  ),
);
