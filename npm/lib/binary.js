import { createRequire } from 'node:module'

const require = createRequire(import.meta.url)

// `rid` is the name .NET and the release archives use for the platform.
export const PLATFORMS = [
  { os: 'linux', cpu: 'x64', rid: 'linux-x64', binary: 'ody' },
  { os: 'linux', cpu: 'arm64', rid: 'linux-arm64', binary: 'ody' },
  { os: 'darwin', cpu: 'x64', rid: 'osx-x64', binary: 'ody' },
  { os: 'darwin', cpu: 'arm64', rid: 'osx-arm64', binary: 'ody' },
  { os: 'win32', cpu: 'x64', rid: 'win-x64', binary: 'ody.exe' },
  { os: 'win32', cpu: 'arm64', rid: 'win-arm64', binary: 'ody.exe' },
]

export function packageName ({ os, cpu }) {
  return `@odyscan/ody-${os}-${cpu}`
}

export function binaryPath (os = process.platform, cpu = process.arch) {
  const platform = PLATFORMS.find(candidate => candidate.os === os && candidate.cpu === cpu)
  if (platform === undefined) throw new Error(`ody has no build for ${os}-${cpu}`)
  const name = packageName(platform)
  const { version } = require('../package.json')
  if (installedVersion(name) !== version) {
    throw new Error(`the package ${name} ${version} is not installed, and it holds the ody program for this computer.\n` +
      'Install @odyscan/ody again with optional dependencies turned on (npm: --include=optional).\n' +
      `If that does not help, check that your npm registry has ${name}.`)
  }
  return require.resolve(`${name}/${platform.binary}`)
}

// Node also looks in parent folders, so what it finds can be another version.
function installedVersion (name) {
  try {
    return require(`${name}/package.json`).version
  } catch {
    return undefined
  }
}
