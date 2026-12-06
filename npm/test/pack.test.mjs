import { test } from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const pkgRoot = join(dirname(fileURLToPath(import.meta.url)), '..')

test('npm pack ships the bin shim, downloader and postinstall hook', () => {
  const packed = spawnSync('npm', ['pack', '--dry-run', '--json'], { cwd: pkgRoot, encoding: 'utf8' })
  assert.equal(packed.status, 0, packed.stderr)
  const result = JSON.parse(packed.stdout)
  const files = (Array.isArray(result) ? result : Object.values(result))[0].files.map(file => file.path)
  for (const expected of ['install.js', 'lib/downloader.js', 'lib/ody.js']) {
    assert.ok(files.includes(expected), `npm pack file list is missing ${expected}`)
  }
})
