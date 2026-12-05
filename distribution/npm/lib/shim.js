// The `ody` bin: runs the binary the postinstall hook downloaded, or downloads
// it first when install scripts were skipped (npm --ignore-scripts, pnpm).
// Returns the exit code instead of exiting, so tests can run it in-process.
import { spawnSync } from 'node:child_process'
import { ensureInstalled } from './downloader.js'

export async function run ({ baseUrl, installDir, argv = [] } = {}) {
  let binary
  try {
    binary = await ensureInstalled({ baseUrl, installDir })
  } catch (cause) {
    console.error(`ody: ${cause.message}`)
    return 1
  }
  const result = spawnSync(binary, argv, { stdio: 'inherit' })
  if (result.error) {
    console.error(`ody: failed to run ${binary} (${result.error.message})`)
    return 1
  }
  return result.status ?? 1
}
