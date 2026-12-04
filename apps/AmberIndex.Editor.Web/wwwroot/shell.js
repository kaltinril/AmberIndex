// The browser half of the editor's shell (BrowserShell.cs): settings in local storage, whether the page runs on a Mac,
// the shortcuts whose browser defaults the page prevents, and the tab's title.

const settingsPrefix = 'amberindex.editor.';

// Local storage throws where the browser forbids it (some private windows, storage turned off): settings then read as
// missing and are not kept, and the editor works on.
export function getSetting(key) {
    try {
        return globalThis.localStorage?.getItem(settingsPrefix + key) ?? null;
    } catch {
        return null;
    }
}

export function setSetting(key, value) {
    try {
        if (value === null || value === undefined) {
            globalThis.localStorage?.removeItem(settingsPrefix + key);
        } else {
            globalThis.localStorage?.setItem(settingsPrefix + key, value);
        }
    } catch {
        // Not kept; see getSetting.
    }
}

// .NET in the browser cannot tell the operating system, so Cmd or Ctrl is decided here.
export function isMac() {
    const platform = globalThis.navigator?.userAgentData?.platform ?? globalThis.navigator?.platform ?? '';
    return /mac|iphone|ipad|ipod/i.test(platform);
}

let reserved = new Set();
let listening = false;

function combination(event) {
    return (event.ctrlKey ? 'ctrl+' : '') + (event.altKey ? 'alt+' : '') + (event.shiftKey ? 'shift+' : '')
        + (event.metaKey ? 'meta+' : '') + (event.key ?? '').toLowerCase();
}

// Prevented on the way down, before the browser acts; the editor still receives the key and runs its command.
function preventReserved(event) {
    if (reserved.has(combination(event))) {
        event.preventDefault();
    }
}

// Combinations as BrowserShortcuts writes them: 'ctrl+s', 'ctrl+shift+p', 'meta+k'.
export function setReservedShortcuts(combinations) {
    reserved = new Set(combinations);
    if (!listening) {
        globalThis.addEventListener('keydown', preventReserved, { capture: true });
        listening = true;
    }
}

// The tab's title: the open file's name, marked with * while it has unsaved changes.
export function setTitle(title) {
    document.title = title;
}
