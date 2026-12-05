# mise channel

`ody` is available in [mise](https://mise.jdx.dev/) through the community
registry's [`ubi`](https://mise.jdx.dev/tools/ubi.html) backend — no plugin
repository to maintain:

```bash
mise use -g ubi:odyscan/ody
```

## Registry entry

One-time submission to
[mise-plugins/mise-registry](https://github.com/mise-plugins/mise-registry);
entries are versionless, so it never needs updating. Verified against ubi's
asset picker (`os.rs` / `arch.rs`), the entry needs no options:

- the release asset names (`ody-osx-arm64.tar.gz`, `ody-linux-x64.tar.gz`,
  `ody-win-x64.zip`, …) match ubi's OS and architecture regexes natively;
- the executable is `ody`, the name ubi derives from the repo;
- release tags are `v<semver>`, and ubi strips the leading `v`, so pinning by
  clean semver (`@1.2.3`) works.

> Submit only after the first `v*` release exists — registry reviews
> check that the tool resolves. Follow the registry's own tools file format
> when opening the PR. Before opening it, check that
> `mise ls-remote ubi:odyscan/ody` lists the
> release and that `mise use` of it installs a working `ody`.
>
> mise deprecated the `ubi:` backend in 2026.4.0 (removal in 2027.1.0); the
> successor is the `github:` backend —
> `github:odyscan/ody`. Evaluate migrating
> the entry to it when submitting the registry PR.
