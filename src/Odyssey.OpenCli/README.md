# Odyscan.Ody: the `ody` CLI as a .NET tool

`ody` finds the NuGet and npm packages a repository uses, checks their feeds for new versions, and writes
one markdown change report per upgrade: release notes, changelog excerpts, security advisories and the
breaking changes between your version and the new one. Everything stays on your machine.

```bash
dotnet tool install --global Odyscan.Ody
cd your-repo
ody discover
ody scan
ody report list
```

This package needs the .NET 11 SDK or runtime. The self-contained binaries, which need no runtime, and the
other install channels are in the [`ody` README](https://github.com/odyscan/ody#readme), along with the
[security model](https://github.com/odyscan/ody/blob/main/docs/security.md).

License: [Apache-2.0](https://github.com/odyscan/ody/blob/main/LICENSE).
