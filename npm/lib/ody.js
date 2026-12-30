#!/usr/bin/env node
// Runs the binary of the platform package npm installed next to this one.
import { spawn } from 'node:child_process'
import { binaryPath } from './binary.js'

function fail (message) {
  console.error(`ody: ${message}`)
  process.exitCode = 1
}

function run (argv) {
  const binary = binaryPath()
  // The terminal sends Ctrl+C, and Ctrl+Break on Windows, to the binary too, so the launcher only waits for it to finish.
  process.on('SIGINT', () => {})
  process.on('SIGBREAK', () => {})
  process.on('SIGTERM', () => child.kill('SIGTERM'))
  process.on('SIGHUP', () => {
    // Windows tells the binary itself that the console closed, and kill() would end it at once.
    if (process.platform !== 'win32') child.kill('SIGHUP')
  })
  const child = spawn(binary, argv, { stdio: 'inherit' })
  child.on('error', error => fail(`failed to run ${binary} (${error.message})`))
  child.on('exit', status => { process.exitCode = status ?? 1 })
}

try {
  run(process.argv.slice(2))
} catch (error) {
  fail(error.message)
}
