// Release archives with a shell script in place of the binary, named like the ones release.yml builds.
import { execFileSync } from 'node:child_process'
import { copyFile, mkdir, writeFile } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { buildPackages } from '../build-packages.mjs'

const fixtures = join(dirname(fileURLToPath(import.meta.url)), 'fixtures')
const script = `
stop () { kill $!; sleep 0.3; echo "stopped by $1"; exit 7; }
if [ "$1" = wait ]; then
  for signal in INT TERM HUP; do trap "stop $signal" $signal; done
  sleep 5 & echo ready; wait
fi
echo "ody $*"
[ "$1" = die ] && kill -TERM $$
[ "$1" = exit ] && exit "$2"
exit 0
`

export async function writeFakeArchives (dir) {
  await mkdir(dir, { recursive: true })
  await writeFile(join(dir, 'LICENSE'), 'license\n')
  for (const rid of ['linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64']) {
    await writeFile(join(dir, 'ody'), `#!/bin/sh\n# fake ${rid}${script}`, { mode: 0o755 })
    execFileSync('tar', ['-czf', join(dir, `ody-${rid}.tar.gz`), '-C', dir, 'ody', 'LICENSE'])
  }
  for (const rid of ['win-x64', 'win-arm64']) {
    await copyFile(join(fixtures, `ody-${rid}.zip`), join(dir, `ody-${rid}.zip`))
  }
}

export async function buildFromFakeArchives (root) {
  const archives = join(root, 'archives')
  const packages = join(root, 'packages')
  await writeFakeArchives(archives)
  buildPackages('1.2.3', archives, packages)
  return packages
}
