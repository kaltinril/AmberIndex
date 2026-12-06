import { dotnet } from './_framework/dotnet.js'
import * as files from './files.js'
import * as shell from './shell.js'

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
    // BrowserShell's [JSImport]s name this one.
    runtime.setModuleImports('shell.js', shell);
    await runtime.runMain(runtime.getConfig().mainAssemblyName, []);
} catch (error) {
    console.error(error);
    showProblem(`The editor could not start (${error?.message ?? error}). Use a current Chrome, Edge, Firefox or Safari, or the desktop editor.`);
}
