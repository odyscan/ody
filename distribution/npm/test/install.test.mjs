import { test } from 'node:test'
import assert from 'node:assert/strict'

import { report } from '../install.js'

test('install report logs the installed path on success', () => {
  const logs = []
  const original = console.log
  console.log = message => logs.push(message)
  try {
    report('/tmp/vendor/ody')
  } finally {
    console.log = original
  }
  assert.deepEqual(logs, ['ody: binary installed to /tmp/vendor/ody'])
})

test('install report warns twice on failure and does not throw', () => {
  const warnings = []
  const original = console.warn
  console.warn = message => warnings.push(message)
  try {
    assert.doesNotThrow(() => report(new Error('HTTP 404')))
  } finally {
    console.warn = original
  }
  assert.deepEqual(warnings, [
    'ody: postinstall download skipped (HTTP 404)',
    'ody: the ody command will download itself on first run',
  ])
})
