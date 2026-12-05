// run() is tested in-process with a seeded install dir, and the real entry
// file once end to end through ODY_INSTALL_DIR.
import { test } from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { chmod, mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, dirname } from 'node:path'
import { fileURLToPath } from 'node:url'

import { run } from '../lib/shim.js'

const here = dirname(fileURLToPath(import.meta.url))

async function withTempDir (fn) {
  const dir = await mkdtemp(join(tmpdir(), 'ody-shim-'))
  try {
    return await fn(dir)
  } finally {
    await rm(dir, { recursive: true, force: true })
  }
}

// Seeds an install dir with an executable `ody` shell script.
async function seedBinary (dir, script) {
  await writeFile(join(dir, 'ody'), script, { mode: 0o755 })
}

// Captures console.error output while fn runs.
async function captureStderr (fn) {
  const lines = []
  const original = console.error
  console.error = (...args) => lines.push(args.join(' '))
  try {
    return { lines, value: await fn() }
  } finally {
    console.error = original
  }
}

test('run returns the exit code of the launched binary', async () => {
  await withTempDir(async dir => {
    await seedBinary(dir, '#!/bin/sh\nexit 3\n')
    assert.equal(await run({ installDir: dir, argv: [] }), 3)
  })
})

test('run maps death by signal to exit code 1', async () => {
  await withTempDir(async dir => {
    await seedBinary(dir, '#!/bin/sh\nkill -TERM $$\n')
    assert.equal(await run({ installDir: dir, argv: [] }), 1)
  })
})

test('run returns 1 with an ody: message when the lazy download fails', async () => {
  await withTempDir(async dir => {
    const readonly = join(dir, 'readonly')
    await mkdir(readonly)
    await chmod(readonly, 0o555)
    const saved = process.env.ODY_INSTALL_DIR
    process.env.ODY_INSTALL_DIR = join(readonly, 'vendor')
    try {
      const { lines, value } = await captureStderr(() => run({ baseUrl: 'http://127.0.0.1:1', argv: [] }))
      assert.equal(value, 1)
      assert.match(lines[0], /^ody: download failed: /)
    } finally {
      if (saved === undefined) delete process.env.ODY_INSTALL_DIR
      else process.env.ODY_INSTALL_DIR = saved
    }
  })
})

test('run returns 1 with an ody: message when the binary cannot be spawned', async () => {
  await withTempDir(async dir => {
    await writeFile(join(dir, 'ody'), 'not executable\n')
    const { lines, value } = await captureStderr(() => run({ installDir: dir, argv: [] }))
    assert.equal(value, 1)
    assert.match(lines[0], /^ody: failed to run /)
  })
})

test('bin shim entry runs the installed binary end to end', async () => {
  await withTempDir(async dir => {
    await seedBinary(dir, '#!/bin/sh\necho "ody $1"\n')
    const result = spawnSync(process.execPath, [join(here, '..', 'lib', 'ody.js'), 'hello'], {
      encoding: 'utf8',
      env: { ...process.env, ODY_INSTALL_DIR: dir },
    })
    assert.equal(result.status, 0, result.stderr)
    assert.equal(result.stdout, 'ody hello\n')
  })
})
