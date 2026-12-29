// Fails when frontend code bypasses Angular's XSS protection.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const banned =
  /innerHTML|outerHTML|insertAdjacentHTML|bypassSecurityTrust|document\.write|\beval\(|new Function\(/;
const problems = [];
const walk = (dir) => {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) {
      walk(path);
    } else if (/\.(ts|html)$/.test(entry.name) && !entry.name.endsWith('.spec.ts')) {
      readFileSync(path, 'utf8')
        .split('\n')
        .forEach(
          (line, i) => banned.test(line) && problems.push(`${path}:${i + 1}: ${line.trim()}`),
        );
    }
  }
};
walk('src');
if (problems.length) {
  console.error('Unsafe DOM usage:\n' + problems.join('\n'));
  process.exit(1);
}
console.log('No unsafe DOM usage found.');
