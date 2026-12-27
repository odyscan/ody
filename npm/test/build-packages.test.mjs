import { after, before, test } from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdtemp, readFile, readdir, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { buildPackages } from '../build-packages.mjs'
import { buildFromFakeArchives, writeFakeArchives } from './fake-archives.mjs'

const platformPackages = [
  ['ody-darwin-arm64', 'darwin', 'arm64', 'osx-arm64', 'ody'],
  ['ody-darwin-x64', 'darwin', 'x64', 'osx-x64', 'ody'],
  ['ody-linux-arm64', 'linux', 'arm64', 'linux-arm64', 'ody'],
  ['ody-linux-x64', 'linux', 'x64', 'linux-x64', 'ody'],
  ['ody-win32-arm64', 'win32', 'arm64', 'win-arm64', 'ody.exe'],
  ['ody-win32-x64', 'win32', 'x64', 'win-x64', 'ody.exe'],
]
let root
let packages

before(async () => {
  root = await mkdtemp(join(tmpdir(), 'ody-npm-'))
  packages = await buildFromFakeArchives(root)
})

after(() => rm(root, { recursive: true, force: true }))

async function manifest (name) {
  return JSON.parse(await readFile(join(packages, name, 'package.json'), 'utf8'))
}

// npm 11 prints an array, later versions an object keyed by package name.
function packedFiles (name) {
  const packed = spawnSync('npm', ['pack', '--dry-run', '--json'], { cwd: join(packages, name), encoding: 'utf8' })
  assert.equal(packed.status, 0, packed.stderr)
  return Object.values(JSON.parse(packed.stdout))[0].files
}

test('builds @odyscan/ody and one package per platform', async () => {
  assert.deepEqual((await readdir(packages)).sort(), ['ody', ...platformPackages.map(([name]) => name)])
})

test('@odyscan/ody has the ody command, pins every platform package and runs no install script', async () => {
  const main = await manifest('ody')
  assert.equal(main.version, '1.2.3')
  assert.deepEqual(main.bin, { ody: 'lib/ody.js' })
  assert.deepEqual(main.optionalDependencies,
    Object.fromEntries(platformPackages.map(([name]) => [`@odyscan/${name}`, '1.2.3'])))
  assert.equal(main.scripts, undefined)
})

test('@odyscan/ody packs the bin and no tests', () => {
  const files = packedFiles('ody').map(file => file.path).sort()
  assert.deepEqual(files, ['README.md', 'lib/binary.js', 'lib/ody.js', 'package.json'])
})

for (const [name, os, cpu, rid, binary] of platformPackages) {
  test(`@odyscan/${name} installs only on ${os} ${cpu} and packs the ${rid} binary`, async () => {
    const { name: fullName, version, os: oses, cpu: cpus } = await manifest(name)
    assert.deepEqual({ fullName, version, oses, cpus }, { fullName: `@odyscan/${name}`, version: '1.2.3', oses: [os], cpus: [cpu] })
    assert.match(await readFile(join(packages, name, binary), 'utf8'), new RegExp(`fake ${rid}\\s`))
    const packed = packedFiles(name).find(file => file.path === binary)
    assert.ok(packed, `npm pack leaves out ${binary}`)
    if (os !== 'win32') assert.equal(packed.mode & 0o111, 0o111, `${binary} is not executable`)
  })
}

test('the release builds the platforms that get a package, and the setup steps name them all', async () => {
  const repo = join(dirname(fileURLToPath(import.meta.url)), '..', '..')
  const workflow = await readFile(join(repo, '.github', 'workflows', 'release.yml'), 'utf8')
  const releasing = await readFile(join(repo, 'RELEASING.md'), 'utf8')
  const rids = platformPackages.map(([, , , rid]) => rid).sort()

  assert.deepEqual([...workflow.matchAll(/\{ rid: ([\w-]+),/g)].map(match => match[1]).sort(), rids)
  assert.deepEqual(workflow.match(/expected="(.+)"/)[1].split(' ').map(asset => asset.match(/^ody-([\w-]+)\./)[1]).sort(), rids)
  assert.deepEqual(releasing.match(/for platform in (.+); do/)[1].split(' ').map(platform => `ody-${platform}`).sort(),
    platformPackages.map(([name]) => name))
})

test('a missing archive stops the build', async () => {
  const archives = join(root, 'incomplete')
  await writeFakeArchives(archives)
  await rm(join(archives, 'ody-osx-x64.tar.gz'))
  assert.throws(() => buildPackages('1.2.3', archives, join(root, 'out-incomplete')), /ody-osx-x64\.tar\.gz/)
})
