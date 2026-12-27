// Builds the npm packages of a release from its archives:
//   node npm/build-packages.mjs <version> <folder with the archives> <output folder>
// Each platform gets a package with its binary. @odyscan/ody lists them all as optional dependencies, and npm
// installs the one whose `os` and `cpu` match.
import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdirSync, readFileSync, realpathSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { PLATFORMS, packageName } from './lib/binary.js'

const source = dirname(fileURLToPath(import.meta.url))
const { scripts, ...main } = JSON.parse(readFileSync(join(source, 'package.json'), 'utf8'))

export function buildPackages (version, archives, output) {
  for (const platform of PLATFORMS) buildPlatformPackage(platform, version, archives, output)

  const folder = join(output, 'ody')
  cpSync(join(source, 'lib'), join(folder, 'lib'), { recursive: true })
  cpSync(join(source, 'README.md'), join(folder, 'README.md'))
  writeManifest(folder, {
    ...main,
    version,
    optionalDependencies: Object.fromEntries(PLATFORMS.map(platform => [packageName(platform), version])),
  })
}

function buildPlatformPackage (platform, version, archives, output) {
  const { os, cpu, rid, binary } = platform
  const name = packageName(platform)
  const folder = join(output, name.replace('@odyscan/', ''))
  mkdirSync(folder, { recursive: true })
  unpack(archives, rid, folder)
  if (!existsSync(join(folder, binary))) throw new Error(`the ${rid} archive has no ${binary}`)
  writeFileSync(join(folder, 'README.md'),
    `# ${name}\n\nThe \`ody\` program for ${os} ${cpu}. Install [\`@odyscan/ody\`](https://www.npmjs.com/package/@odyscan/ody) instead of this package.\n`)
  writeManifest(folder, {
    name,
    version,
    description: `The ody program for ${os} ${cpu}`,
    license: main.license,
    repository: main.repository,
    homepage: main.homepage,
    os: [os],
    cpu: [cpu],
    // Yarn Plug'n'Play keeps packages zipped, and a binary inside a zip cannot run.
    preferUnplugged: true,
  })
}

function unpack (archives, rid, folder) {
  if (rid.startsWith('win-')) {
    execFileSync('unzip', ['-q', join(archives, `ody-${rid}.zip`), '-d', folder])
  } else {
    execFileSync('tar', ['-xzf', join(archives, `ody-${rid}.tar.gz`), '-C', folder])
  }
}

function writeManifest (folder, manifest) {
  writeFileSync(join(folder, 'package.json'), `${JSON.stringify(manifest, null, 2)}\n`)
}

if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [version, archives, output] = process.argv.slice(2)
  if (!output) throw new Error('usage: node npm/build-packages.mjs <version> <folder with the archives> <output folder>')
  buildPackages(version, archives, output)
}
