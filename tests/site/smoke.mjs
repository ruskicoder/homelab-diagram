// Browser test of the built site: serves it, drives headless Chrome over the DevTools protocol (no npm packages),
// and fails on any request outside the site, any content security policy violation or any script error.
// Usage: node tests/site/smoke.mjs <site-folder> <base-path>
//        node tests/site/smoke.mjs <https-address-of-the-published-site>
import { createServer } from 'node:http';
import { readFile, mkdtemp, readdir, stat } from 'node:fs/promises';
import { existsSync, readFileSync } from 'node:fs';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';
import { join, normalize, extname } from 'node:path';

const [site, basePath] = process.argv.slice(2);
const published = /^https:\/\//.test(site ?? '') ? new URL(site) : null;
if (!published && (!site || !basePath)) throw new Error('usage: smoke.mjs <site-folder> <base-path> | <https-address>');
const base = published ? published.pathname : basePath;

const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
  '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.png': 'image/png', '.woff2': 'font/woff2' };

const server = createServer(async (req, res) => {
  const path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (!path.startsWith(base)) { res.writeHead(404).end(); return; }
  const file = join(site, normalize('/' + path.slice(base.length)), path.endsWith('/') ? 'index.html' : '');
  try {
    const body = await readFile(file);
    res.writeHead(200, { 'content-type': TYPES[extname(file)] ?? 'application/octet-stream' }).end(body);
  } catch { res.writeHead(404).end(); }
});
if (!published) await new Promise(ok => server.listen(0, '127.0.0.1', ok));
const origin = published ? published.origin : `http://127.0.0.1:${server.address().port}`;

const profile = await mkdtemp(join(tmpdir(), 'chrome-'));
const downloads = await mkdtemp(join(tmpdir(), 'downloads-'));
const chrome = spawn(process.env.CHROME ?? 'google-chrome', ['--headless=new', '--no-sandbox', '--remote-debugging-port=0',
  `--user-data-dir=${profile}`, '--no-first-run', '--disable-background-networking', '--window-size=1600,1000', 'about:blank'],
  { stdio: 'ignore' });
const sleep = ms => new Promise(ok => setTimeout(ok, ms));
const portFile = join(profile, 'DevToolsActivePort');
const portReady = () => existsSync(portFile) && readFileSync(portFile, 'utf8').includes('\n');
for (let i = 0; i < 600 && !portReady(); i++) await sleep(100);
if (!portReady()) { chrome.kill(); throw new Error('Chrome did not open its DevTools port within 60 seconds'); }
const [port, wsPath] = readFileSync(portFile, 'utf8').split('\n');

const ws = new WebSocket(`ws://127.0.0.1:${port}${wsPath}`);
await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Error('no DevTools socket')); });
let nextId = 0;
const waiting = new Map();
const requests = [];
const problems = [];
let downloaded = false;
ws.onmessage = e => {
  const m = JSON.parse(e.data);
  if (m.id) {
    const w = waiting.get(m.id);
    waiting.delete(m.id);
    m.error ? w.fail(new Error(m.error.message)) : w.ok(m.result);
    return;
  }
  const p = m.params;
  if (m.method === 'Network.requestWillBeSent') requests.push(p.request.url);
  if (m.method === 'Network.webSocketCreated') requests.push(p.url);
  if (m.method === 'Runtime.exceptionThrown') problems.push('exception: ' + (p.exceptionDetails.exception?.description ?? p.exceptionDetails.text));
  if (m.method === 'Runtime.consoleAPICalled' && p.type === 'error') problems.push('console: ' + p.args.map(a => a.description ?? a.value).join(' '));
  if (m.method === 'Log.entryAdded' && (p.entry.level === 'error' || p.entry.source === 'security')) problems.push(`log: ${p.entry.text} ${p.entry.url ?? ''}`);
  if (m.method === 'Browser.downloadProgress' && p.state === 'completed') downloaded = true;
};
const send = (method, params = {}, sessionId) => new Promise((ok, fail) => {
  const id = ++nextId;
  waiting.set(id, { ok, fail });
  ws.send(JSON.stringify({ id, method, params, sessionId }));
});

const { targetId } = await send('Target.createTarget', { url: 'about:blank' });
const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
const page = (method, params) => send(method, params, sessionId);
for (const domain of ['Page', 'Runtime', 'Network', 'Log']) await page(`${domain}.enable`);
await send('Browser.setDownloadBehavior', { behavior: 'allowAndName', downloadPath: downloads, eventsEnabled: true });
await page('Page.addScriptToEvaluateOnNewDocument', { source:
  "window.__violations=[];addEventListener('securitypolicyviolation',e=>__violations.push(e.violatedDirective+' '+e.blockedURI));" });

const evaluate = async expression => {
  const r = await page('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
  return r.result.value;
};
async function until(what, expression, seconds = 90) {
  for (let i = 0; i < seconds * 10; i++) {
    if (await evaluate(expression)) return;
    await sleep(100);
  }
  throw new Error(`timed out: ${what}\n${problems.join('\n')}`);
}
// Clicks the first visible button or tab with this text.
const click = text => evaluate(`(() => {
  const b = [...document.querySelectorAll('button, [role=tab]')].find(e => e.offsetParent !== null && e.textContent.trim() === ${JSON.stringify(text)});
  b?.click();
  return !!b;
})()`);
const violations = () => evaluate('window.__violations');

let failed = null;
try {
  await page('Page.navigate', { url: origin + base });
  await until('the editor', "!!document.querySelector('.canvas-empty')");

  if (!await click('Load example lab')) throw new Error('no "Load example lab" button');
  await until('the example lab', "!document.querySelector('.canvas-empty')");
  await sleep(1500);   // autosave

  // the icon picker offers built-in icons and the project's own, all as data: pictures
  await click('Outline');
  await until('the outline', "document.querySelectorAll('[role=treeitem]').length > 3");
  const rows = await evaluate("document.querySelectorAll('[role=treeitem]').length");
  let picker = false;
  for (let i = 0; i < rows && !picker; i++) {
    await evaluate(`document.querySelectorAll('[role=treeitem]')[${i}]?.click()`);
    await sleep(300);
    picker = await click('Add icon…');
  }
  if (!picker) throw new Error('no "Add icon…" button on any outline row');
  await until('the icon picker', "document.querySelectorAll('.icon-grid img').length > 10");
  const outside = await evaluate("[...document.querySelectorAll('.icon-grid img')].filter(i => !i.src.startsWith('data:')).length");
  if (outside) throw new Error(`${outside} picker pictures are not data: pictures`);
  await evaluate("document.querySelector('.modal [data-close]').click()");

  // PNG export draws the SVG with its embedded fonts and downloads it
  if (!await click('Export image')) throw new Error('no "Export image" button');
  await until('the export dialog', "!!document.querySelector('#export-title')");
  await evaluate("document.querySelector('.modal .btn.primary').click()");
  for (let i = 0; i < 600 && !downloaded; i++) await sleep(100);
  if (!downloaded) throw new Error('the PNG export did not download');
  const files = await readdir(downloads);
  const size = files.length ? (await stat(join(downloads, files[0]))).size : 0;
  if (size < 20000) throw new Error(`the PNG export is only ${size} bytes`);

  // a device dragged from the palette lands on the canvas
  const rowCount = "document.querySelectorAll('[role=treeitem]').length";
  await click('Outline');
  await until('the outline', `${rowCount} > 3`);
  const before = await evaluate(rowCount);
  await click('Add');
  await until('the palette', "!!document.querySelector('.palette-item')");
  const dragged = await evaluate(`(() => {
    const item = document.querySelector('.palette-item[data-key]');
    const canvas = document.querySelector('.canvas-wrap svg:has(.canvas-bg)') ?? document.querySelector('.canvas-wrap svg');
    const r = canvas.getBoundingClientRect();
    const dt = new DataTransfer();
    const at = { bubbles: true, cancelable: true, dataTransfer: dt, clientX: r.left + r.width - 60, clientY: r.top + r.height - 60 };
    item.dispatchEvent(new DragEvent('dragstart', at));
    const key = window.homelabPreset;
    canvas.dispatchEvent(new DragEvent('dragover', at));
    canvas.dispatchEvent(new DragEvent('drop', at));
    item.dispatchEvent(new DragEvent('dragend', at));
    return key === item.dataset.key;
  })()`);
  if (!dragged) throw new Error('dragging from the palette did not start');
  await sleep(1500);   // the drop and the autosave
  await click('Outline');
  await until('the dropped device in the outline', `${rowCount} > ${before}`, 20);

  // the autosave comes back after a reload
  const firstViolations = await violations();
  await page('Page.reload');
  await sleep(500);
  await until('the restored diagram', "!!document.querySelector('.toolbar') && !document.querySelector('.canvas-empty')");
  await sleep(1000);

  const seen = [...firstViolations, ...await violations()];
  if (seen.length) throw new Error('content security policy violations:\n' + seen.join('\n'));
  if (problems.length) throw new Error('script or load errors:\n' + problems.join('\n'));
  const foreign = requests.filter(u => !u.startsWith(origin + base) && !u.startsWith('data:') && !u.startsWith('blob:') && u !== 'about:blank');
  if (foreign.length) throw new Error('requests outside the site:\n' + foreign.join('\n'));
  if (requests.length < 10) throw new Error(`only ${requests.length} requests seen, the watch is broken`);

  // control: the policy does block an outside request
  const blocked = await evaluate("fetch('https://example.com/').then(() => false, () => true)");
  await sleep(300);
  if (!blocked || !(await violations()).some(v => v.startsWith('connect-src'))) throw new Error('the policy did not block an outside fetch');

  console.log(`ok: ${requests.length} requests, all from the site; PNG ${size} bytes; outside fetch blocked`);
} catch (e) {
  failed = e;
} finally {
  chrome.kill();
  if (server.listening) server.close();
  ws.close();
}
if (failed) { console.error(failed.message); process.exit(1); }
process.exit(0);
