// Postinstall hook: downloads the ody binary for this platform from the
// release matching the package version (or ODY_VERSION). A failure only
// warns, because the bin downloads on first run.
import { realpathSync } from 'node:fs'
import { installBinary } from './lib/downloader.js'
import { pathToFileURL } from 'node:url'

export function report (pathOrError) {
  if (pathOrError instanceof Error) {
    console.warn(`ody: postinstall download skipped (${pathOrError.message})`)
    console.warn('ody: the ody command will download itself on first run')
    return
  }
  console.log(`ody: binary installed to ${pathOrError}`)
}

// Only when run as `node install.js`, not when imported by tests.
if (process.argv[1] && import.meta.url === pathToFileURL(realpathSync(process.argv[1])).href) {
  installBinary().then(report, report)
}
