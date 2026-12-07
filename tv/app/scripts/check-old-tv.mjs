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
// The build lowers newer CSS in stylesheets only, not in React style props. Chromium
// before 87 (Tizen 6.5 and older) has no `inset`: an inline one leaves the box unsized.
const inset = /[{,]\s*inset\s*:/.exec(source);
if (inset) {
  console.error('dist/assets/app.js sets `inset` in an inline style, which Chromium before 87 ignores:');
  console.error('  near ' + JSON.stringify(source.slice(Math.max(0, inset.index - 60), inset.index + 20)));
  console.error('  Put it in a stylesheet, or use top, right, bottom and left.');
  process.exit(1);
}
console.log('dist/assets/app.js runs on Chromium 63 (Tizen 5.0) and newer.');
