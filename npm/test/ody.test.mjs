// The bin, run as installed: build-packages.mjs builds the packages from fake archives, and each test lays them out
// in a node_modules folder.
import { after, before, test } from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { cp, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

import { binaryPath } from '../lib/binary.js'
import { buildFromFakeArchives } from './fake-archives.mjs'

const thisPlatformPackage = `ody-${process.platform}-${process.arch}`
let root
let packages

before(async () => {
  root = await mkdtemp(join(tmpdir(), 'ody-npm-'))
  packages = await buildFromFakeArchives(root)
})

after(() => rm(root, { recursive: true, force: true }))

async function install (...names) {
  const project = await mkdtemp(join(root, 'project-'))
  const scope = join(project, 'node_modules', '@odyscan')
  for (const name of names) await cp(join(packages, name), join(scope, name), { recursive: true })
  return scope
}

function runOdy (scope, ...argv) {
  return spawnSync(process.execPath, [join(scope, 'ody', 'lib', 'ody.js'), ...argv], { encoding: 'utf8' })
}

test('ody runs the binary of the platform package with its arguments and exit code', async () => {
  const result = runOdy(await install('ody', thisPlatformPackage), 'exit', '3')
  assert.equal(result.stdout, 'ody exit 3\n', result.stderr)
  assert.equal(result.status, 3)
})

test('ody exits with 1 when a signal ends the binary', async () => {
  assert.equal(runOdy(await install('ody', thisPlatformPackage), 'die').status, 1)
})

test('ody says how to reinstall when the platform package is missing', async () => {
  const result = runOdy(await install('ody'))
  assert.equal(result.status, 1)
  assert.match(result.stderr, new RegExp(`^ody: the package @odyscan/${thisPlatformPackage} 1\\.2\\.3 is not installed.*registry has @odyscan/${thisPlatformPackage}\\.\n$`, 's'))
  assert.match(result.stderr, /--include=optional/)
})

test('ody does not run a platform package of another version from a parent folder', async () => {
  const scope = await install('ody', thisPlatformPackage)
  const manifestPath = join(scope, thisPlatformPackage, 'package.json')
  const manifest = JSON.parse(await readFile(manifestPath, 'utf8'))
  await writeFile(manifestPath, JSON.stringify({ ...manifest, version: '0.0.1' }))
  const result = runOdy(scope)
  assert.equal(result.status, 1)
  assert.equal(result.stdout, '')
  assert.match(result.stderr, /1\.2\.3 is not installed/)
})

test('ody exits with 1 and a message when the binary cannot run', async () => {
  const scope = await install('ody', thisPlatformPackage)
  await rm(join(scope, thisPlatformPackage, 'ody'))
  await writeFile(join(scope, thisPlatformPackage, 'ody'), 'not executable\n')
  const result = runOdy(scope)
  assert.equal(result.status, 1)
  assert.match(result.stderr, /^ody: failed to run /)
})

test('binaryPath names the computer when ody has no build for it', () => {
  assert.throws(() => binaryPath('freebsd', 'x64'), /^Error: ody has no build for freebsd-x64$/)
  assert.throws(() => binaryPath('linux', 'ia32'), /^Error: ody has no build for linux-ia32$/)
})
