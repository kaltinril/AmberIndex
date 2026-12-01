// Node.js entry for the browser-wasm per-frame measurement (T14.1.2); benchmarks/README.md has the commands.
//   node main.mjs              steady state of every read (forwarded to Program.Main)
//   node main.mjs --cold-all N first call of every read, N fresh processes per read, averaged
//   node main.mjs --cold Name  first call of one read (what --cold-all starts); --list prints the read names
import { execFileSync } from 'node:child_process';
import { cpus } from 'node:os';
import { fileURLToPath } from 'node:url';

const self = fileURLToPath(import.meta.url);
const args = process.argv.slice(2);

if (args[0] === '--cold-all') {
    const launches = Number.parseInt(args[1] ?? '3', 10);
    if (!(launches > 0)) {
        console.error('--cold-all needs a positive launch count');
        process.exit(2);
    }

    const run = (extra) => execFileSync(process.execPath, [self, ...extra], { encoding: 'utf8' });
    console.log(`Node ${process.version}, V8 ${process.versions.v8}, ${cpus()[0].model}`);
    console.log(`First call after building the set, ${launches} fresh processes per read`);
    console.log('');
    console.log('| Method | Mean ns | Min ns | Max ns | Allocated B (first launch) |');
    console.log('|---|---:|---:|---:|---:|');
    const names = run(['--list']).split(/\r?\n/).filter((line) => /^\w+$/.test(line));
    for (const name of names) {
        const times = [];
        let allocated = '';
        for (let launch = 0; launch < launches; launch++) {
            const line = run(['--cold', name]).split(/\r?\n/).find((l) => l.startsWith(`COLD ${name} `));
            if (!line) {
                console.error(`No COLD line for ${name}`);
                process.exit(1);
            }

            const [, , ns, bytes] = line.split(' ');
            times.push(Number(ns));
            if (launch === 0) {
                allocated = bytes;
            }
        }

        const mean = times.reduce((a, b) => a + b, 0) / times.length;
        console.log(`| ${name} | ${mean.toFixed(1)} | ${Math.min(...times).toFixed(1)} | ${Math.max(...times).toFixed(1)} | ${allocated} |`);
    }

    process.exit(0);
}

if (args.length === 0) {
    console.log(`Engine:    Node ${process.version}, V8 ${process.versions.v8}, ${process.platform} ${process.arch}, ${cpus()[0].model}`);
}

const { dotnet } = await import('./_framework/dotnet.js');
const exitCode = await dotnet.withApplicationArguments(...args).run();
process.exit(exitCode);
