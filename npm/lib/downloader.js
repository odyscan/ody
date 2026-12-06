// Downloads the release asset for this platform, verifies its checksum and
// extracts `ody`. Asset names (ody-{os}-{arch}.{tar.gz|zip} + .sha256) match
// what install.sh, install.ps1 and the Homebrew formula use.
import { execFile } from 'node:child_process'
import { createHash } from 'node:crypto'
import { chmodSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { promisify } from 'node:util'

const execFileAsync = promisify(execFile)

const here = dirname(fileURLToPath(import.meta.url))
const pkgRoot = join(here, '..')
const pkg = JSON.parse(readFileSync(join(pkgRoot, 'package.json'), 'utf8'))
const VENDOR_DIR = join(pkgRoot, 'vendor')

const PLATFORMS = { linux: 'linux', darwin: 'osx', win32: 'win' }
const ARCHES = { x64: 'x64', arm64: 'arm64' }

export function resolveAsset (platform = process.platform, arch = process.arch) {
  const os = PLATFORMS[platform]
  if (os === undefined) throw new Error(`unsupported platform '${platform}'`)
  const cpu = ARCHES[arch]
  if (cpu === undefined) throw new Error(`unsupported architecture '${arch}'`)
  const zip = os === 'win'
  return { asset: `ody-${os}-${cpu}.${zip ? 'zip' : 'tar.gz'}`, binary: zip ? 'ody.exe' : 'ody', zip }
}

export function defaultBaseUrl () {
  const repo = process.env.ODY_REPO || 'odyscan/ody'
  const prefix = process.env.ODY_RELEASE_PREFIX || 'v'
  const version = process.env.ODY_VERSION || pkg.version
  return `https://github.com/${repo}/releases/download/${prefix}${version}`
}

async function fetchOrThrow (url) {
  let response
  try {
    response = await fetch(url)
  } catch (cause) {
    throw new Error(`download failed: ${url} (${cause.message})`)
  }
  if (!response.ok) {
    throw new Error(`download failed: ${url} (HTTP ${response.status})`)
  }
  return Buffer.from(await response.arrayBuffer())
}

function sha256 (buffer) {
  return createHash('sha256').update(buffer).digest('hex')
}

function binaryPath (dir, binary) {
  return join(dir, binary)
}

async function extract (archivePath, { zip, installDir }) {
  try {
    await execFileAsync('tar', zip ? ['-xf', archivePath] : ['-xzf', archivePath], { cwd: installDir })
  } catch (cause) {
    throw new Error(`failed to unpack ${archivePath} (${cause.message}); 'tar' is required`)
  }
}

// Returns the path of the installed binary.
export async function installBinary ({ platform, arch, baseUrl, installDir } = {}) {
  const { asset, binary, zip } = resolveAsset(platform, arch)
  const base = baseUrl || defaultBaseUrl()
  const target = installDir || VENDOR_DIR

  const [archive, checksum] = await Promise.all([
    fetchOrThrow(`${base}/${asset}`),
    fetchOrThrow(`${base}/${asset}.sha256`),
  ])

  const expected = checksum.toString('utf8').trim().split(/\s+/)[0]
  const actual = sha256(archive)
  if (actual !== expected) {
    throw new Error(`checksum mismatch: expected ${expected}, got ${actual} for ${asset}`)
  }

  mkdirSync(target, { recursive: true })
  const archivePath = join(target, asset)
  writeFileSync(archivePath, archive)
  await extract(archivePath, { zip, installDir: target })
  const installed = binaryPath(target, binary)
  if (!existsSync(installed)) {
    throw new Error(`archive ${asset} did not contain an '${binary}' binary`)
  }
  if (!zip) chmodSync(installed, 0o755)
  rmSync(archivePath, { force: true })
  return installed
}

// Downloads on first run when postinstall was skipped. ODY_INSTALL_DIR
// overrides the vendor dir, as in install.sh.
export async function ensureInstalled ({ baseUrl, installDir } = {}) {
  const { binary } = resolveAsset()
  const target = installDir || process.env.ODY_INSTALL_DIR || VENDOR_DIR
  const installed = binaryPath(target, binary)
  if (existsSync(installed)) return installed
  return installBinary({ baseUrl, installDir: target })
}
