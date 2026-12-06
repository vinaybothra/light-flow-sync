// Fails the build when the launcher's script uses syntax that the oldest supported TV
// cannot run. Tizen 5.0 TVs (2019) have Chromium 63, which reads ECMAScript 2018; a
// newer operator such as ?? stops the whole script there and the screen stays blank.
import { readFileSync } from 'node:fs';
import { parse } from 'acorn';

const file = new URL('../dist/assets/app.js', import.meta.url);
const source = readFileSync(file, 'utf8');
try {
  parse(source, { ecmaVersion: 2018 });
} catch (error) {
  const at = typeof error.pos === 'number' ? error.pos : 0;
  console.error('dist/assets/app.js needs a newer browser than Chromium 63 (Tizen 5.0):');
  console.error('  ' + error.message + ' near ' + JSON.stringify(source.slice(Math.max(0, at - 60), at + 20)));
  process.exit(1);
}
console.log('dist/assets/app.js runs on Chromium 63 (Tizen 5.0) and newer.');
