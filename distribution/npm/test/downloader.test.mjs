import { test } from 'node:test'
import assert from 'node:assert/strict'
import { createServer } from 'node:http'
import { once } from 'node:events'
import { mkdtemp, writeFile, rm, readFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, dirname } from 'node:path'
import { fileURLToPath } from 'node:url'
import { execFileSync, spawnSync } from 'node:child_process'
import crypto from 'node:crypto'

import { resolveAsset, installBinary, ensureInstalled, defaultBaseUrl } from '../lib/downloader.js'

const here = dirname(fileURLToPath(import.meta.url))
const pkg = JSON.parse(await readFile(join(here, '..', 'package.json'), 'utf8'))

// Starts a server on an ephemeral loopback port.
async function listen (server) {
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  return { server, baseUrl: `http://127.0.0.1:${server.address().port}` }
}

// Builds an ody-{os}-{arch} tar.gz + .sha256 pair like the release workflow
// and serves it in place of GitHub.
async function serveReleaseFixture ({ asset, binaryName }) {
  const dir = await mkdtemp(join(tmpdir(), 'ody-dist-'))
  const archive = join(dir, asset)
  await writeFile(join(dir, binaryName), '#!/bin/sh\necho ody\n', { mode: 0o755 })
  execFileSync('tar', ['-czf', archive, '-C', dir, binaryName])
  const hash = crypto.createHash('sha256').update(await readFile(archive)).digest('hex')
  await writeFile(`${archive}.sha256`, `${hash}  ${asset}\n`)

  // Served from disk on every request so tests can tamper with the pair.
  const server = createServer((req, res) => {
    const file = req.url === `/${asset}` ? archive
      : req.url === `/${asset}.sha256` ? `${archive}.sha256`
        : null
    if (file === null) {
      res.writeHead(404).end('not found')
      return
    }
    readFile(file).then(
      body => res.writeHead(200).end(body),
      () => res.writeHead(500).end('fixture error'),
    )
  })
  return { ...(await listen(server)), dir }
}

// Serves the files of a directory by name, for the committed zip fixture.
async function serveDir (dir) {
  const server = createServer((req, res) => {
    readFile(join(dir, req.url.slice(1))).then(
      body => res.writeHead(200).end(body),
      () => res.writeHead(404).end('not found'),
    )
  })
  return listen(server)
}

// Runs fn with a throwaway install dir and always cleans up after.
async function withInstallTarget (fixture, fn) {
  const target = await mkdtemp(join(tmpdir(), 'ody-vendor-'))
  try {
    return await fn(target)
  } finally {
    fixture.server.close()
    await rm(target, { recursive: true, force: true })
    if (fixture.dir) await rm(fixture.dir, { recursive: true, force: true })
  }
}

// bsdtar (macOS, Windows) extracts zip, GNU tar does not. Only Windows gets
// zips, so the zip test skips on GNU tar.
let tarHandlesZip
async function tarExtractsZip () {
  if (tarHandlesZip === undefined) {
    const out = await mkdtemp(join(tmpdir(), 'ody-zipprobe-'))
    try {
      const probed = spawnSync('tar', ['-xf', join(here, 'fixtures', 'ody-win-x64.zip'), '-C', out], { stdio: 'ignore' })
      tarHandlesZip = probed.status === 0
    } finally {
      await rm(out, { recursive: true, force: true })
    }
  }
  return tarHandlesZip
}

test('resolveAsset maps every supported platform to the distribution contract', () => {
  assert.deepEqual(resolveAsset('linux', 'x64'), { asset: 'ody-linux-x64.tar.gz', binary: 'ody', zip: false })
  assert.deepEqual(resolveAsset('linux', 'arm64'), { asset: 'ody-linux-arm64.tar.gz', binary: 'ody', zip: false })
  assert.deepEqual(resolveAsset('darwin', 'x64'), { asset: 'ody-osx-x64.tar.gz', binary: 'ody', zip: false })
  assert.deepEqual(resolveAsset('darwin', 'arm64'), { asset: 'ody-osx-arm64.tar.gz', binary: 'ody', zip: false })
  assert.deepEqual(resolveAsset('win32', 'x64'), { asset: 'ody-win-x64.zip', binary: 'ody.exe', zip: true })
  assert.deepEqual(resolveAsset('win32', 'arm64'), { asset: 'ody-win-arm64.zip', binary: 'ody.exe', zip: true })
})

test('resolveAsset rejects unsupported platforms and architectures with actionable errors', () => {
  assert.throws(() => resolveAsset('freebsd', 'x64'), /unsupported platform 'freebsd'/)
  assert.throws(() => resolveAsset('linux', 'ia32'), /unsupported architecture 'ia32'/)
})

test('installBinary downloads, checksum-verifies and extracts the binary', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'ody' })
  await withInstallTarget(fixture, async target => {
    const installed = await installBinary({ baseUrl: fixture.baseUrl, installDir: target })
    assert.equal(installed, join(target, 'ody'))
    const launched = spawnSync(installed, { encoding: 'utf8' })
    assert.equal(launched.status, 0)
    assert.equal(launched.stdout, 'ody\n')
    await assert.rejects(readFile(join(target, 'ody-linux-x64.tar.gz')))
  })
})

test('installBinary handles the Windows zip channel', async t => {
  if (!await tarExtractsZip()) return t.skip('system tar cannot extract zip archives (GNU tar)')
  const fixture = await serveDir(join(here, 'fixtures'))
  await withInstallTarget(fixture, async target => {
    const installed = await installBinary({ platform: 'win32', baseUrl: fixture.baseUrl, installDir: target })
    assert.equal(installed, join(target, 'ody.exe'))
    assert.equal(await readFile(installed, 'utf8'), 'fake\r\n')
  })
})

test('installBinary refuses an archive whose checksum does not match', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'ody' })
  await withInstallTarget(fixture, async target => {
    const archive = join(fixture.dir, 'ody-linux-x64.tar.gz')
    const bogus = crypto.createHash('sha256').update('tampered').digest('hex')
    await writeFile(`${archive}.sha256`, `${bogus}  ody-linux-x64.tar.gz\n`)
    await assert.rejects(
      installBinary({ baseUrl: fixture.baseUrl, installDir: target }),
      /checksum mismatch/,
    )
  })
})

test('installBinary reports a missing release asset clearly', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'ody' })
  fixture.server.close()
  await withInstallTarget(fixture, async target => {
    await assert.rejects(
      installBinary({ baseUrl: fixture.baseUrl, installDir: target }),
      /download failed/,
    )
  })
})

test('installBinary reports the HTTP status of a missing asset', async () => {
  const fixture = await listen(createServer((req, res) => res.writeHead(404).end('not found')))
  await withInstallTarget(fixture, async target => {
    await assert.rejects(
      installBinary({ baseUrl: fixture.baseUrl, installDir: target }),
      /download failed: .*HTTP 404/,
    )
  })
})

test('installBinary fails extraction when the archive is not a real archive', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'ody' })
  await withInstallTarget(fixture, async target => {
    const archive = join(fixture.dir, 'ody-linux-x64.tar.gz')
    const garbage = 'definitely not a tarball'
    await writeFile(archive, garbage)
    const hash = crypto.createHash('sha256').update(garbage).digest('hex')
    await writeFile(`${archive}.sha256`, `${hash}  ody-linux-x64.tar.gz\n`)
    await assert.rejects(
      installBinary({ baseUrl: fixture.baseUrl, installDir: target }),
      /failed to unpack/,
    )
  })
})

test('installBinary rejects an archive whose entry is not the ody binary', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'wrong' })
  await withInstallTarget(fixture, async target => {
    await assert.rejects(
      installBinary({ baseUrl: fixture.baseUrl, installDir: target }),
      /did not contain an 'ody' binary/,
    )
  })
})

test('ensureInstalled downloads lazily when the binary is absent', async () => {
  const fixture = await serveReleaseFixture({ asset: 'ody-linux-x64.tar.gz', binaryName: 'ody' })
  await withInstallTarget(fixture, async target => {
    const installed = await ensureInstalled({ baseUrl: fixture.baseUrl, installDir: target })
    assert.equal(installed, join(target, 'ody'))
  })
})

test('ensureInstalled does not touch the network when the binary is present', async () => {
  const target = await mkdtemp(join(tmpdir(), 'ody-vendor-'))
  try {
    await writeFile(join(target, 'ody'), '#!/bin/sh\n', { mode: 0o755 })
    const installed = await ensureInstalled({ baseUrl: 'http://127.0.0.1:1', installDir: target })
    assert.equal(installed, join(target, 'ody'))
  } finally {
    await rm(target, { recursive: true, force: true })
  }
})

test('defaultBaseUrl derives the release URL from package metadata and ODY_* overrides', () => {
  const vars = ['ODY_VERSION', 'ODY_REPO', 'ODY_RELEASE_PREFIX']
  const saved = Object.fromEntries(vars.map(name => [name, process.env[name]]))
  try {
    for (const name of vars) delete process.env[name]
    assert.equal(defaultBaseUrl(), `https://github.com/odyscan/ody/releases/download/v${pkg.version}`)
    process.env.ODY_VERSION = '1.2.3'
    assert.equal(defaultBaseUrl(), 'https://github.com/odyscan/ody/releases/download/v1.2.3')
    delete process.env.ODY_VERSION
    process.env.ODY_REPO = 'acme/widget'
    assert.equal(defaultBaseUrl(), `https://github.com/acme/widget/releases/download/v${pkg.version}`)
    delete process.env.ODY_REPO
    process.env.ODY_RELEASE_PREFIX = 'cli-v'
    assert.equal(defaultBaseUrl(), `https://github.com/odyscan/ody/releases/download/cli-v${pkg.version}`)
  } finally {
    for (const name of vars) {
      if (saved[name] === undefined) delete process.env[name]
      else process.env[name] = saved[name]
    }
  }
})
