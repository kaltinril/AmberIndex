import { dotnet } from './_framework/dotnet.js'
import * as files from './files.js'

function showProblem(message) {
    const status = document.getElementById('splash-status');
    if (status) {
        status.textContent = message;
        status.classList.add('splash-error');
    }
    document.querySelector('.splash-bar')?.remove();
}

try {
    if (typeof WebAssembly !== 'object') {
        throw new Error('this browser has no WebAssembly');
    }

    const runtime = await dotnet.create();
    // BrowserFiles' [JSImport]s name this module.
    runtime.setModuleImports('files.js', files);
    await runtime.runMain(runtime.getConfig().mainAssemblyName, []);
} catch (error) {
    console.error(error);
    showProblem(`The editor could not start (${error?.message ?? error}). Use a current Chrome, Edge, Firefox or Safari, or the desktop editor.`);
}
