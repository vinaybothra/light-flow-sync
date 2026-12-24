#!/usr/bin/env node
// Opens the demo build in the real browser engines of older Samsung TVs and checks each
// screen: script errors, the stage filling 1920x1080, nothing focusable drawn off screen,
// no page overflow. Saves a screenshot of every screen. The build's own check
// (check-old-tv.mjs) reads the script; this one draws it.
//
//   npm run build:demo
//   LFS_CHROMIUM_DIR=<folder> node scripts/check-old-engines.mjs [dist] [--out <dir>]
//        [--versions 63,69,76,85] [--states idle,setup,...] [--keys "ArrowDown,Enter"] [--jobs 4]
//
// The folder holds one unpacked Chromium snapshot per version: <folder>/63/chrome-linux/
// or <folder>/63/chrome-mac/. .github/workflows/old-engines.yml shows where they come from.
// --no-sandbox is set because these builds predate current sandbox rules; only local files
// are opened. Needs Node 22 (built-in WebSocket). Exit code 1 when any screen fails.
import { spawn } from 'node:child_process';
import { mkdirSync, writeFileSync, existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

const args = process.argv.slice(2);
const opt = (name, fallback) => { const i = args.indexOf('--' + name); return i < 0 ? fallback : args.splice(i, 2)[1]; };
const out = resolve(opt('out', 'old-tv-shots'));
const versions = opt('versions', '63,69,76,85').split(',');
const states = opt('states', 'setup,idle,syncing,error,busy-area,resting,lost-light,no-picture,no-service,scheduled,advanced,many').split(',');
const keys = opt('keys', '').split(',').filter(Boolean);
const jobs = Math.max(1, Number(opt('jobs', '4')) || 1);
const dist = resolve(args[0] || 'dist');
const root = process.env.LFS_CHROMIUM_DIR;
if (!root) { console.error('Set LFS_CHROMIUM_DIR to the folder with the Chromium builds.'); process.exit(2); }
if (!existsSync(join(dist, 'index.html'))) { console.error('No index.html in ' + dist + '. Build with: npm run build:demo'); process.exit(2); }
mkdirSync(out, { recursive: true });

const KEYCODES = { ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Enter: 13, Back: 10009, Escape: 27 };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// Runs in the page. Written in old syntax on purpose: Chromium 63 has to read it.
const PROBE = `(function () {
  var w = window.innerWidth, h = window.innerHeight, problems = [];
  var stage = document.querySelector('.stage');
  if (!stage) problems.push('no .stage element: the app did not draw');
  else { var s = stage.getBoundingClientRect();
    if (Math.abs(s.width - w) > 1 || Math.abs(s.height - h) > 1) problems.push('.stage is ' + Math.round(s.width) + 'x' + Math.round(s.height) + ', not ' + w + 'x' + h); }
  var el = document.scrollingElement || document.documentElement;
  if (el.scrollWidth > w + 1 || el.scrollHeight > h + 1) problems.push('page overflows: ' + el.scrollWidth + 'x' + el.scrollHeight);
  var off = [], list = document.querySelectorAll('button, [tabindex]');
  for (var i = 0; i < list.length; i++) { var r = list[i].getBoundingClientRect();
    if (r.width === 0 && r.height === 0) continue;
    if (r.left < -1 || r.top < -1 || r.right > w + 1 || r.bottom > h + 1) off.push((list[i].textContent || '').trim().slice(0, 30)); }
  if (off.length) problems.push(off.length + ' focusable off screen: ' + off.slice(0, 4).join(' | '));
  var a = document.activeElement;
  return JSON.stringify({ problems: problems, focus: a && a !== document.body ? (a.textContent || '').trim().slice(0, 40) : '', buttons: list.length });
})()`;

async function cdp(port) {
  let target;
  for (let i = 0; i < 600 && !target; i++) {
    try { target = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find((t) => t.type === 'page'); } catch { /* not up yet */ }
    if (!target) await sleep(100);
  }
  if (!target) throw new Error('the browser did not start');
  const ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((ok, bad) => { ws.onopen = ok; ws.onerror = () => bad(new Error('no DevTools socket')); });
  let id = 0; const waiting = new Map(); const errors = [];
  ws.onmessage = (m) => { const d = JSON.parse(m.data);
    if (d.id && waiting.has(d.id)) { waiting.get(d.id)(d); waiting.delete(d.id); }
    if (d.method === 'Runtime.exceptionThrown') { const e = d.params.exceptionDetails; errors.push((e.exception && e.exception.description || e.text || '').split('\n')[0]); }
    if (d.method === 'Runtime.consoleAPICalled' && d.params.type === 'error') errors.push('console.error: ' + d.params.args.map((a) => a.value || a.description || '').join(' ').slice(0, 200)); };
  const send = (method, params = {}) => new Promise((ok, bad) => { waiting.set(++id, ok); ws.send(JSON.stringify({ id, method, params }));
    setTimeout(() => bad(new Error(method + ' got no answer in 20 s')), 20000); });
  return { send, errors, close: () => ws.close() };
}

// One browser per version, side by side: they share nothing but the processor. --jobs 1
// runs them one after another, for a machine that is busy with something else.
let failed = 0, next = 0;
async function check(v, p) {
  const bin = join(root, v, process.platform === 'darwin' ? 'chrome-mac/Chromium.app/Contents/MacOS/Chromium' : 'chrome-linux/chrome');
  if (!existsSync(bin)) { console.error(`Chromium ${v} is missing: ${bin}`); failed++; return; }
  const profile = mkdtempSync(join(tmpdir(), 'lfs-chromium-'));
  const child = spawn(bin, ['--headless', '--no-sandbox', '--disable-gpu', '--hide-scrollbars', '--window-size=1920,1080', '--force-device-scale-factor=1',
    '--allow-file-access-from-files', `--remote-debugging-port=${p}`, `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });
  try {
    const tab = await cdp(p);
    await tab.send('Runtime.enable'); await tab.send('Page.enable');
    for (const state of states) {
      tab.errors.length = 0;
      await tab.send('Page.navigate', { url: 'file://' + join(dist, 'index.html') + '?state=' + state });
      await sleep(2500);
      for (const key of keys) {
        const code = KEYCODES[key]; if (!code) throw new Error('unknown key ' + key);
        for (const type of ['rawKeyDown', 'keyUp']) await tab.send('Input.dispatchKeyEvent', { type, key, code: key, windowsVirtualKeyCode: code, nativeVirtualKeyCode: code });
        await sleep(600);
      }
      const r = await tab.send('Runtime.evaluate', { expression: PROBE, returnByValue: true });
      let probe; try { probe = JSON.parse(r.result.result.value); } catch { probe = { problems: ['the page could not be read: ' + JSON.stringify(r.result || r.error).slice(0, 200)] }; }
      const problems = [...tab.errors.map((e) => 'script error: ' + e), ...probe.problems];
      const shot = await tab.send('Page.captureScreenshot', { format: 'png' });
      const name = `chromium${v}-${state}${keys.length ? '-' + keys.join('+') : ''}.png`;
      if (shot.result && shot.result.data) writeFileSync(join(out, name), Buffer.from(shot.result.data, 'base64'));
      if (problems.length) failed++;
      console.log(`${problems.length ? 'FAIL' : 'ok  '} Chromium ${v} ${state.padEnd(11)} ${problems.join('; ') || 'focus: ' + (probe.focus || 'none')}`);
    }
    tab.close();
  } catch (error) { failed++; console.log(`FAIL Chromium ${v}: ${error.message}`); }
  child.kill('SIGKILL'); await sleep(300); rmSync(profile, { recursive: true, force: true });
}
const base = 9400 + (process.pid % 500) * 10;      // two runs at once do not share a port
await Promise.all(Array.from({ length: Math.min(jobs, versions.length) }, async () => {
  while (next < versions.length) { const i = next++; await check(versions[i], base + i); }
}));
console.log(failed ? `\n${failed} failed. Screenshots: ${out}` : `\nAll screens passed. Screenshots: ${out}`);
process.exit(failed ? 1 : 0);
