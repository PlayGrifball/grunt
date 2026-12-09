// generate-gateway-openapi.ps1 run by pwsh in a repository of its own, with a dotnet that writes the document and then
// exits as told. Linux only: the stand-in is a shell script.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, copyFileSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const script = fileURLToPath(new URL('./generate-gateway-openapi.ps1', import.meta.url));

function run(t, buildExitCode) {
  const root = mkdtempSync(join(tmpdir(), 'generate-openapi-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  for (const directory of ['.github/scripts', 'Grunt/Grunt.Gateway.Host', 'Grunt/Grunt.Gateway.TypeScript', 'bin']) {
    mkdirSync(join(root, directory), { recursive: true });
  }
  const copy = join(root, '.github/scripts/generate-gateway-openapi.ps1');
  copyFileSync(script, copy);
  const document = join(root, 'Grunt/Grunt.Gateway.TypeScript/openapi.json');
  writeFileSync(join(root, 'bin/dotnet'), `#!/bin/sh\necho '{}' > '${document}'\nexit ${buildExitCode}\n`);
  chmodSync(join(root, 'bin/dotnet'), 0o755);

  // No $PSNativeCommandUseErrorActionPreference, like publish.yml
  const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-File', copy], {
    env: { ...process.env, PATH: join(root, 'bin') + delimiter + process.env.PATH },
    encoding: 'utf8',
  });
  return { status: result.status, output: `${result.error ?? ''}${result.stdout}${result.stderr}` };
}

test('a build that succeeds leaves the script succeeding', t => {
  const { status, output } = run(t, 0);

  assert.equal(status, 0, output);
});

test('a build that fails after writing the document fails the script', t => {
  const { status, output } = run(t, 1);

  assert.notEqual(status, 0, output);
  assert.match(output, /dotnet build exited with 1/);
});
