#!/usr/bin/env node
// Runs the binary of the platform package npm installed next to this one.
import { spawnSync } from 'node:child_process'
import { binaryPath } from './binary.js'

function run (argv) {
  const binary = binaryPath()
  const { error, status } = spawnSync(binary, argv, { stdio: 'inherit' })
  if (error) throw new Error(`failed to run ${binary} (${error.message})`)
  return status ?? 1
}

try {
  process.exitCode = run(process.argv.slice(2))
} catch (error) {
  console.error(`ody: ${error.message}`)
  process.exitCode = 1
}
