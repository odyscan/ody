# Third-party notices

The `ody` release binaries are self-contained: they bundle the .NET runtime and the libraries below. Each
keeps its own license. This file goes in every release archive.

| Component | License | Copyright | Source |
|---|---|---|---|
| .NET runtime, Microsoft.Extensions.\*, Microsoft.Data.Sqlite, System.CommandLine | MIT | © .NET Foundation and Contributors; © Microsoft Corporation | https://github.com/dotnet/runtime, https://github.com/dotnet/command-line-api |
| NuGet.Frameworks, NuGet.Versioning | Apache-2.0 | © Microsoft Corporation | https://github.com/NuGet/NuGet.Client |
| OpenTelemetry .NET | Apache-2.0 | Copyright The OpenTelemetry Authors | https://github.com/open-telemetry/opentelemetry-dotnet |
| SQLitePCLRaw | Apache-2.0 | Copyright 2014-2025 SourceGear, LLC | https://github.com/ericsink/SQLitePCL.raw |
| SQLite | Public domain | | https://sqlite.org/copyright.html |
| Spectre.Console, Spectre.Console.Ansi | MIT | Copyright (c) Patrik Svensson, Phil Scott, Nils Andresen, Cédric Luthi | https://github.com/spectreconsole/spectre.console |
| AngleSharp | MIT | Copyright 2013-2027, AngleSharp | https://github.com/AngleSharp/AngleSharp |
| YamlDotNet | MIT | Copyright (c) Antoine Aubry and contributors | https://github.com/aaubry/YamlDotNet |
| TextCopy | MIT | Copyright (c) 2018 Simon Cropp | https://github.com/CopyText/TextCopy |
| PrettyPrompt | MPL-2.0 | The PrettyPrompt contributors | https://github.com/waf/PrettyPrompt |

The .NET runtime lists the third-party code it includes in its own notices file. Every release archive
carries the copy that matches the bundled runtime, as `dotnet-THIRD-PARTY-NOTICES.TXT`.

## PrettyPrompt (MPL-2.0)

`ody` uses PrettyPrompt 7.0.0 unmodified. Its source code is available at
https://github.com/waf/PrettyPrompt, and the license text at https://mozilla.org/MPL/2.0/.

## Apache License 2.0

The full text is in [`LICENSE`](LICENSE), the same license `ody` itself uses.

## MIT License

The MIT components above are licensed under these terms, with the copyright line shown in the table:

```text
Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without
limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO
EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN
AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE
OR OTHER DEALINGS IN THE SOFTWARE.
```
