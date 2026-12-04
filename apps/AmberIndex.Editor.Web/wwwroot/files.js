// The browser half of the editor's file access (BrowserFiles.cs): what Avalonia's storage provider does not cover.

// Chromium's File System Access pickers, which give a handle the editor can write back to. Firefox and Safari have
// neither, and no browser offers them outside a secure context.
export function hasFileSystemAccess() {
    return typeof globalThis.showOpenFilePicker === 'function' && typeof globalThis.showSaveFilePicker === 'function';
}

// Asks for one file through a file input and reads it: { name, bytes }, or null when the dialog is cancelled. The
// input's cancel event (Firefox 91, Safari 16.4, Chrome 113) is what lets a cancelled dialog answer at all.
export function pickFile(accept) {
    return new Promise((resolve, reject) => {
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = accept;
        // In the document but off screen: Safari on iOS ignores a click on a detached or hidden input.
        Object.assign(input.style, { position: 'fixed', top: '-10000px', left: '-10000px' });
        document.body.appendChild(input);

        input.addEventListener('cancel', () => {
            input.remove();
            resolve(null);
        }, { once: true });
        input.addEventListener('change', async () => {
            input.remove();
            const file = input.files?.[0];
            if (!file) {
                resolve(null);
                return;
            }

            try {
                resolve({ name: file.name, bytes: new Uint8Array(await file.arrayBuffer()) });
            } catch (error) {
                reject(error);
            }
        }, { once: true });
        input.click();
    });
}

// Downloads a copy of the bytes (a MemoryView over .NET memory, copied here before returning) under the given name. A
// binary type, so no browser converts line endings or adds a charset: the file is exactly the editor's bytes.
export function download(name, content) {
    const url = URL.createObjectURL(new Blob([content.slice()], { type: 'application/octet-stream' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.style.display = 'none';
    document.body.appendChild(link);
    link.click();
    link.remove();
    // Not revoked at once: a browser may still be reading the blob after click() returns.
    setTimeout(() => URL.revokeObjectURL(url), 60000);
}

function askBeforeLeaving(event) {
    event.preventDefault();
    event.returnValue = '';
}

// While there are unsaved changes, closing or reloading the tab asks first (with the browser's own question).
export function setUnsavedChanges(unsaved) {
    if (unsaved) {
        globalThis.addEventListener('beforeunload', askBeforeLeaving);
    } else {
        globalThis.removeEventListener('beforeunload', askBeforeLeaving);
    }
}
