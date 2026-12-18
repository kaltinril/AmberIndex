// The browser smoke for the token editor's browser head (T04.9.3): serves the published site from a subfolder, as GitHub
// Pages does, opens it in headless Chrome or Edge, opens a token file, edits one value, saves, and compares the
// download with the expected bytes. Node alone, with no package: the browser is driven over the DevTools protocol's
// pipe (--remote-debugging-pipe).
//
//   node eng/editor-web-smoke.mjs <published wwwroot> [--browser <path>] [--screenshots <folder>]
//
// Two runs. The first removes the native pickers, so the editor opens through the file input and saves by download, the
// way Firefox and Safari do. The second opens two files as layers the way Chromium does, through the File System Access
// pickers, which the page answers with handles in the origin's private file system (a headless browser cannot answer
// the system's own picker), edits a token in each layer and saves once: each file must be written back through its own
// handle, byte for byte, with nothing downloaded. The editor is drawn into a canvas, so the script drives it with the
// keyboard and a click, and reads what it did from the tab's title, the download and the files.

import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, readFile, readdir, rm, stat, writeFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import path from 'node:path';

const viewport = { width: 1280, height: 800 };
const fileName = 'smoke.tokens.json';
const stepTimeout = 30_000;
const startTimeout = 120_000;

// A byte order mark, CRLF line endings, uneven spacing, a comment, $extensions and number text a serializer would
// rewrite: only the edited number may differ in the download.
const lines = value => [
    '{',
    '  // kept as written',
    '  "Enemy": {',
    '    "$type": "number",',
    `    "Speed":   { "$value": ${value}, "$description": "Walk speed" },`,
    '    "Spread": { "$value": 0.350, "$extensions": { "com.example": [1,2,  3] } },',
    '    "Boss": { "$value": "{Enemy.Speed}" }',
    '  }',
    '}',
    '',
].join('\r\n');
const bytesOf = text => Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), Buffer.from(text, 'utf8')]);
const original = bytesOf(lines('120'));
const expected = bytesOf(lines('140'));

// The layers run: a base and a file over it that sets Enemy.Speed; Speed is edited in the top file, Spread in the base.
const baseLines = spread => [
    '{',
    '  "Enemy": {',
    '    "$type": "number",',
    '    "Speed": { "$value": 120 },',
    `    "Spread": { "$value": ${spread} }`,
    '  }',
    '}',
    '',
].join('\r\n');
const topLines = speed => `{\n  "Enemy": {\n    "Speed": { "$value": ${speed} }\n  }\n}\n`;
const layerFiles = {
    'base.tokens.json': { original: Buffer.from(baseLines('0.350')), expected: Buffer.from(baseLines('0.5')) },
    'top.tokens.json': { original: Buffer.from(topLines('200')), expected: Buffer.from(topLines('250')) },
};

// Answers the File System Access pickers with handles in the origin's private file system: an open takes the next name
// the script queued, a save as creates the suggested name.
const privatePickers = `(() => {
    const queue = globalThis.__smokePicks = [];
    const root = () => navigator.storage.getDirectory();
    globalThis.showOpenFilePicker = async () => {
        const name = queue.shift();
        if (!name) throw new DOMException('No file queued.', 'AbortError');
        return [await (await root()).getFileHandle(name)];
    };
    globalThis.showSaveFilePicker = async options =>
        (await root()).getFileHandle(options?.suggestedName ?? 'saved.tokens.json', { create: true });
})();`;

const contentTypes = {
    '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css',
    '.json': 'application/json', '.svg': 'image/svg+xml', '.wasm': 'application/wasm',
};

const delay = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));

async function until(what, timeout, probe) {
    const end = Date.now() + timeout;
    let last;
    for (;;) {
        last = await probe();
        if (last.done) {
            return last.value;
        }

        if (Date.now() > end) {
            throw new Error(`Timed out after ${timeout / 1000} s waiting for ${what}; last seen: ${JSON.stringify(last.seen)}`);
        }

        await delay(100);
    }
}

function parseArguments(args) {
    const options = { site: null, browser: process.env.EDITOR_SMOKE_BROWSER ?? null, screenshots: null };
    for (let i = 0; i < args.length; i++) {
        if (args[i] === '--browser' || args[i] === '--screenshots') {
            const name = args[i].slice(2);
            options[name] = args[++i];
        } else {
            options.site = args[i];
        }
    }

    if (!options.site) {
        throw new Error('Usage: node eng/editor-web-smoke.mjs <published wwwroot> [--browser <path>] [--screenshots <folder>]');
    }

    return options;
}

function findBrowser() {
    const found = [
        '/usr/bin/google-chrome', '/usr/bin/chromium', '/usr/bin/chromium-browser', '/usr/bin/microsoft-edge',
        '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
        'C:/Program Files/Google/Chrome/Application/chrome.exe',
        'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    ].find(existsSync);
    if (!found) {
        throw new Error('No Chrome, Chromium or Edge found; name one with --browser <path>.');
    }

    return found;
}

// The site under /editor/ only: a path that is not relative asks for something outside it and gets a 404.
async function serve(site) {
    const root = path.resolve(site);
    const missing = [];
    // An error inside the async handler would be unhandled and end the smoke: a malformed escape (decodeURIComponent's
    // URIError) is answered 400 and counted as missing, anything else 500.
    const server = createServer(async (request, response) => {
        try {
            const url = new URL(request.url, 'http://localhost');
            let file = null;
            if (url.pathname.startsWith('/editor/')) {
                const relative = decodeURIComponent(url.pathname.slice('/editor/'.length)) || 'index.html';
                const candidate = path.resolve(root, relative);
                file = candidate.startsWith(root + path.sep) && existsSync(candidate) && (await stat(candidate)).isFile() ? candidate : null;
            }

            if (!file) {
                missing.push(url.pathname);
                response.writeHead(404).end();
                return;
            }

            response.writeHead(200, { 'Content-Type': contentTypes[path.extname(file)] ?? 'application/octet-stream' });
            response.end(await readFile(file));
        } catch (error) {
            if (error instanceof URIError) {
                missing.push(request.url);
            }

            if (response.headersSent) {
                response.destroy();
            } else {
                response.writeHead(error instanceof URIError ? 400 : 500).end();
            }
        }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    return { server, missing, url: `http://localhost:${server.address().port}/editor/` };
}

// The DevTools protocol over file descriptors 3 (to the browser) and 4 (from it), one JSON message per NUL.
class Browser {
    #next = 1;
    #pending = new Map();
    #listeners = [];

    constructor(executable, profile) {
        this.process = spawn(executable, [
            '--headless=new', '--remote-debugging-pipe', `--user-data-dir=${profile}`, '--no-first-run',
            '--no-default-browser-check', '--disable-extensions', '--disable-background-networking',
            `--window-size=${viewport.width},${viewport.height}`, '--force-device-scale-factor=1',
            // Software WebGL: a CI runner has no graphics card.
            '--enable-unsafe-swiftshader', '--lang=en-US', 'about:blank',
        ], { stdio: ['ignore', 'ignore', 'ignore', 'pipe', 'pipe'] });
        this.exited = new Promise(resolve => this.process.once('exit', resolve));
        this.process.once('exit', code => this.#fail(new Error(`The browser exited with code ${code}.`)));
        this.process.once('error', error => this.#fail(error));
        this.process.stdio[3].on('error', error => this.#fail(error));

        let buffered = Buffer.alloc(0);
        this.process.stdio[4].on('data', chunk => {
            buffered = Buffer.concat([buffered, chunk]);
            for (let end = buffered.indexOf(0); end >= 0; end = buffered.indexOf(0)) {
                this.#receive(JSON.parse(buffered.subarray(0, end).toString('utf8')));
                buffered = buffered.subarray(end + 1);
            }
        });
    }

    on(method, handler) {
        this.#listeners.push({ method, handler });
    }

    send(method, params = {}, sessionId = undefined) {
        const id = this.#next++;
        return new Promise((resolve, reject) => {
            this.#pending.set(id, { method, resolve, reject });
            this.process.stdio[3].write(JSON.stringify({ id, method, params, sessionId }) + '\0');
        });
    }

    #receive(message) {
        if (message.id === undefined) {
            for (const { method, handler } of this.#listeners) {
                if (method === message.method) {
                    handler(message.params);
                }
            }

            return;
        }

        const pending = this.#pending.get(message.id);
        this.#pending.delete(message.id);
        if (message.error) {
            pending?.reject(new Error(`${pending.method}: ${message.error.message}`));
        } else {
            pending?.resolve(message.result);
        }
    }

    #fail(error) {
        for (const { reject } of this.#pending.values()) {
            reject(error);
        }

        this.#pending.clear();
    }
}

const controlKey = 2;
const shiftKey = 8;

class Page {
    constructor(browser, sessionId, screenshots) {
        this.browser = browser;
        this.sessionId = sessionId;
        this.screenshots = screenshots;
    }

    send(method, params) {
        return this.browser.send(method, params, this.sessionId);
    }

    async evaluate(expression) {
        const { result, exceptionDetails } = await this.send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
        if (exceptionDetails) {
            throw new Error(`${expression}: ${exceptionDetails.text}`);
        }

        return result.value;
    }

    async key(key, code, virtualKey, modifiers = 0) {
        const text = modifiers === 0 && key.length === 1 ? key : key === 'Enter' ? '\r' : undefined;
        const common = { key, code, windowsVirtualKeyCode: virtualKey, modifiers };
        await this.send('Input.dispatchKeyEvent', { type: text ? 'keyDown' : 'rawKeyDown', text, ...common });
        await this.send('Input.dispatchKeyEvent', { type: 'keyUp', ...common });
    }

    control(letter) {
        return this.key(letter.toLowerCase(), `Key${letter}`, letter.charCodeAt(0), controlKey);
    }

    async type(text) {
        for (const character of text) {
            const virtualKey = character === '.' ? 190 : character.toUpperCase().charCodeAt(0);
            const code = character === '.' ? 'Period' : /\d/.test(character) ? `Digit${character}` : `Key${character.toUpperCase()}`;
            await this.key(character, code, virtualKey);
        }
    }

    async click(x, y) {
        const common = { x, y, button: 'left', clickCount: 1 };
        await this.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y });
        await this.send('Input.dispatchMouseEvent', { type: 'mousePressed', ...common });
        await this.send('Input.dispatchMouseEvent', { type: 'mouseReleased', ...common });
    }

    title(what, matches, timeout = stepTimeout) {
        return until(what, timeout, async () => {
            const title = await this.evaluate('document.title');
            return { done: matches(title), value: title, seen: title };
        });
    }

    async screenshot(name) {
        if (this.screenshots) {
            const { data } = await this.send('Page.captureScreenshot', { format: 'png' });
            await writeFile(path.join(this.screenshots, `${name}.png`), Buffer.from(data, 'base64'));
        }
    }
}

async function openPage(browser, url, screenshots, pickers) {
    const { targetId } = await browser.send('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await browser.send('Target.attachToTarget', { targetId, flatten: true });
    const page = new Page(browser, sessionId, screenshots);
    await page.send('Page.enable');
    await page.send('Runtime.enable');
    await page.send('Emulation.setDeviceMetricsOverride', { ...viewport, deviceScaleFactor: 1, mobile: false });
    await page.send('Page.addScriptToEvaluateOnNewDocument', { source: pickers });
    await page.send('Page.setInterceptFileChooserDialog', { enabled: true });
    await page.send('Page.navigate', { url });
    return page;
}

async function started(page) {
    await until('the editor to start', startTimeout, async () => {
        const seen = await page.evaluate(`({
            canvas: !!document.querySelector('#out canvas'),
            splash: document.querySelector('.avalonia-splash:not(.splash-close) #splash-status')?.textContent ?? null })`);
        return { done: seen.canvas && seen.splash === null, seen };
    });
    await delay(500);
}

// Go to token (Ctrl+P), then select the inspector's number field's text, type the value and commit with Enter.
async function editNumber(page, token, value) {
    await page.control('P');
    await delay(300);
    await page.type(token);
    await delay(300);
    await page.key('Enter', 'Enter', 13);
    await delay(500);
    await page.click(577, 267);
    await page.control('A');
    await page.type(value);
    await page.key('Enter', 'Enter', 13);
    await delay(300);
}

const privateFile = name => `(async () => {
    const file = await (await (await navigator.storage.getDirectory()).getFileHandle(${JSON.stringify(name)})).getFile();
    return [...new Uint8Array(await file.arrayBuffer())];
})()`;

// Opens base.tokens.json, adds top.tokens.json as a layer over it (the palette's Add layer...), edits Enemy.Speed, which
// the top file defines, and Enemy.Spread, which only the base defines, saves once, and compares both files.
async function layers(page) {
    await started(page);
    for (const [name, file] of Object.entries(layerFiles)) {
        await page.evaluate(`(async () => {
            const handle = await (await navigator.storage.getDirectory()).getFileHandle(${JSON.stringify(name)}, { create: true });
            const writable = await handle.createWritable();
            await writable.write(new Uint8Array(${JSON.stringify([...file.original])}));
            await writable.close();
        })()`);
    }

    await page.evaluate(`__smokePicks.push('base.tokens.json', 'top.tokens.json')`);
    await page.control('O');
    await page.title('the base file to open', title => title.includes('base.tokens.json'));
    await page.key('p', 'KeyP', 80, controlKey | shiftKey);
    await delay(300);
    await page.type('add layer');
    await delay(300);
    await page.key('Enter', 'Enter', 13);
    await page.title('the top file to open as a layer', title => title.includes('top.tokens.json') && title.includes('2 layers'));
    await page.screenshot('6-layers');

    await editNumber(page, 'enemy.speed', '250');
    await editNumber(page, 'enemy.spread', '0.5');
    await page.title('the edits to mark the files unsaved', title => title.includes('*'));
    await page.screenshot('7-layers-edited');

    await page.control('S');
    await page.title('the save to clear the unsaved mark', title => !title.includes('*'));
    for (const [name, file] of Object.entries(layerFiles)) {
        const bytes = Buffer.from(await page.evaluate(privateFile(name)));
        if (!bytes.equals(file.expected)) {
            throw new Error(`The layer ${name} holds other bytes than expected after the save:\n${bytes.toString('utf8')}`);
        }
    }

    await page.screenshot('8-layers-saved');
}

async function run({ site, browser: executable, screenshots }) {
    if (!existsSync(path.join(site, 'index.html'))) {
        throw new Error(`${site} holds no index.html; publish apps/AmberIndex.Editor.Web first.`);
    }

    if (screenshots) {
        await mkdir(screenshots, { recursive: true });
    }

    const work = await mkdtemp(path.join(tmpdir(), 'amberindex-editor-smoke-'));
    const downloads = path.join(work, 'downloads');
    const source = path.join(work, fileName);
    await mkdir(downloads);
    await writeFile(source, original);

    const { server, missing, url } = await serve(site);
    const browser = new Browser(executable ?? findBrowser(), path.join(work, 'profile'));
    const problems = [];
    let page;
    try {
        browser.on('Runtime.exceptionThrown', ({ exceptionDetails }) =>
            problems.push(exceptionDetails.exception?.description ?? exceptionDetails.text));
        browser.on('Runtime.consoleAPICalled', ({ type, args }) => {
            if (type === 'error') {
                problems.push(args.map(arg => arg.value ?? arg.description).join(' '));
            }
        });
        await browser.send('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: downloads, eventsEnabled: true });
        const chooser = new Promise(resolve => browser.on('Page.fileChooserOpened', resolve));
        const downloaded = new Promise(resolve => browser.on('Browser.downloadProgress', event => {
            if (event.state !== 'inProgress') {
                resolve(event.state);
            }
        }));

        page = await openPage(browser, url, screenshots, 'delete globalThis.showOpenFilePicker; delete globalThis.showSaveFilePicker;');
        await started(page);
        await page.screenshot('1-started');

        // Ctrl+O before anything is clicked: the editor takes the keyboard when it shows, so shortcuts work at once.
        await page.control('O');
        const { backendNodeId } = await withTimeout(chooser, 'the file input to open');
        await page.send('DOM.setFileInputFiles', { files: [source], backendNodeId });
        await page.title('the file to open', title => title.includes(fileName) && !title.includes('*'));
        await page.screenshot('2-opened');

        // Go to token (Ctrl+P), which selects it and shows it in the inspector.
        await page.control('P');
        await delay(300);
        await page.type('enemy.speed');
        await delay(300);
        await page.key('Enter', 'Enter', 13);
        await delay(500);
        await page.screenshot('3-selected');

        // The inspector's number field for Enemy.Speed: select its text, type the new value, and commit with Enter.
        await page.click(577, 267);
        await page.control('A');
        await page.type('140');
        await page.key('Enter', 'Enter', 13);
        await page.title('the edit to mark the file unsaved', title => title.includes(fileName) && title.includes('*'));
        await page.screenshot('4-edited');

        await page.control('S');
        const state = await withTimeout(downloaded, 'the download');
        if (state !== 'completed') {
            throw new Error(`The download ended as '${state}'.`);
        }

        const saved = await until('the downloaded file', stepTimeout, async () => {
            const names = await readdir(downloads);
            return { done: names.includes(fileName), value: path.join(downloads, fileName), seen: names };
        });
        const bytes = await readFile(saved);
        if (!bytes.equals(expected)) {
            const at = [...expected].findIndex((byte, i) => bytes[i] !== byte);
            throw new Error(`The download differs from the expected bytes at offset ${at < 0 ? expected.length : at} `
                + `(${bytes.length} bytes, expected ${expected.length}):\n${bytes.toString('utf8')}`);
        }

        await page.title('the save to clear the unsaved mark', title => title.includes(fileName) && !title.includes('*'));
        await page.screenshot('5-saved');
        await page.send('Page.close');

        page = await openPage(browser, url, screenshots, privatePickers);
        await layers(page);
        const extraDownloads = (await readdir(downloads)).filter(name => name !== fileName);
        if (extraDownloads.length > 0) {
            throw new Error(`Saving the layers downloaded ${extraDownloads.join(', ')} instead of writing through the handles.`);
        }

        if (missing.length > 0) {
            throw new Error(`The page asked for files outside the site or missing from it: ${missing.join(', ')}`);
        }

        if (problems.length > 0) {
            throw new Error(`The page reported errors:\n${problems.join('\n')}`);
        }
    } catch (error) {
        await page?.screenshot('failure').catch(() => {});
        if (problems.length > 0) {
            error.message += `\nThe page reported:\n${problems.join('\n')}`;
        }

        throw error;
    } finally {
        await browser.send('Browser.close').catch(() => {});
        await withTimeout(browser.exited, 'the browser to exit').catch(() => browser.process.kill());
        server.close();
        await rm(work, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 }).catch(() => {});
    }
}

function withTimeout(promise, what) {
    let timer;
    const timeout = new Promise((_, reject) => {
        timer = setTimeout(() => reject(new Error(`Timed out after ${stepTimeout / 1000} s waiting for ${what}.`)), stepTimeout);
    });
    return Promise.race([promise, timeout]).finally(() => clearTimeout(timer));
}

try {
    await run(parseArguments(process.argv.slice(2)));
    console.log('Editor web smoke OK');
} catch (error) {
    console.error(`Editor web smoke FAILED: ${error.message}`);
    process.exitCode = 1;
}
