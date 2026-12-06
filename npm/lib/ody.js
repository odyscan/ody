#!/usr/bin/env node
import { run } from './shim.js'

process.exit(await run({ argv: process.argv.slice(2) }))
