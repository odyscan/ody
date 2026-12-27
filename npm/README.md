# @odyscan/ody

The npm package of the open-source `ody` CLI: local-first dependency change detection for NuGet and npm.

```bash
npm install -g @odyscan/ody
ody --help
```

## How it works

`ody` is a self-contained program. Each platform has its own npm package that holds it, such as
`@odyscan/ody-linux-x64`. `@odyscan/ody` lists them all as optional dependencies, so npm installs only the one for
your OS and CPU, from the registry you use. No install script runs, and nothing is downloaded from anywhere else.

If `ody` says that a platform package is not installed, npm skipped it. Either optional dependencies were turned off
in a project install (`npm install @odyscan/ody --include=optional` turns them on), or your registry does not have the
package.

## Requirements

Node `>= 22`, on Linux, macOS or Windows, each on x64 or arm64. Linux needs glibc, so Alpine does not work.

Usage, the security model and the other ways to install are in the
[`ody` README](https://github.com/odyscan/ody#readme).
