using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetConfigReaderTests
{
    [Test]
    public async Task ReadSources_WithSinglePackageSource_ReturnsUrlMap()
    {
        var files = new Dictionary<string, string>
        {
            ["nuget.config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                </configuration>
                """
        };
        var reader = new NuGetConfigReader(new FakeFileSystem(files), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.Sources).ContainsKey("nuget.org");
        await Assert.That(result.Sources["nuget.org"]).IsEqualTo("https://api.nuget.org/v3/index.json");
    }

    [Test]
    public async Task ReadSources_WithPackageSourceMapping_MapsPackageToSource()
    {
        var files = new Dictionary<string, string>
        {
            ["nuget.config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                    <add key="internal" value="https://pkgs.company.com/nuget/v3/index.json" />
                  </packageSources>
                  <packageSourceMapping>
                    <packageSource key="internal">
                      <package pattern="Company.*" />
                    </packageSource>
                    <packageSource key="nuget.org">
                      <package pattern="*" />
                    </packageSource>
                  </packageSourceMapping>
                </configuration>
                """
        };
        var reader = new NuGetConfigReader(new FakeFileSystem(files), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.PackageMappings).ContainsKey("Company.*");
        await Assert.That(result.PackageMappings["Company.*"]).IsEqualTo("https://pkgs.company.com/nuget/v3/index.json");
        await Assert.That(result.PackageMappings).ContainsKey("*");
        await Assert.That(result.PackageMappings["*"]).IsEqualTo("https://api.nuget.org/v3/index.json");
    }

    [Test]
    public async Task ReadSources_WithNoNuGetConfig_ReturnsDefault()
    {
        var reader = new NuGetConfigReader(new FakeFileSystem(new Dictionary<string, string>()), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.Sources).IsEmpty();
        await Assert.That(result.PackageMappings).IsEmpty();
        await Assert.That(result.DefaultSourceUrl).IsEqualTo("https://api.nuget.org/v3/index.json");
        await Assert.That(result.ReadFailed).IsFalse();
    }

    [Test]
    public async Task ReadSources_WithMalformedConfig_FallsBackToDefaultAndFlagsTheFailure()
    {
        var files = new Dictionary<string, string> { ["nuget.config"] = "<configuration><packageSources>" };
        var reader = new NuGetConfigReader(new FakeFileSystem(files), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultSourceUrl).IsEqualTo("https://api.nuget.org/v3/index.json");
        await Assert.That(result.ReadFailed).IsTrue();
    }

    [Test]
    public async Task ReadSources_WithDotNuGetConfigOnly_ReadsIt()
    {
        var files = new Dictionary<string, string>
        {
            [".nuget/NuGet.Config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="dot-nuget-feed" value="https://dot.example.com/nuget/v3/index.json" />
                  </packageSources>
                </configuration>
                """
        };
        var reader = new NuGetConfigReader(new FakeFileSystem(files), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.Sources).ContainsKey("dot-nuget-feed");
        await Assert.That(result.Sources["dot-nuget-feed"]).IsEqualTo("https://dot.example.com/nuget/v3/index.json");
    }

    [Test]
    public async Task ReadSources_WithNestedConfigs_CloserConfigTakesPrecedence()
    {
        var files = new Dictionary<string, string>
        {
            ["nuget.config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="parent-feed" value="https://parent.example.com/nuget/v3/index.json" />
                  </packageSources>
                </configuration>
                """,
            ["subdir/nuget.config"] = """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="child-feed" value="https://child.example.com/nuget/v3/index.json" />
                  </packageSources>
                </configuration>
                """
        };
        var reader = new NuGetConfigReader(new FakeFileSystem(files), NullLogger<NuGetConfigReader>.Instance);

        var result = reader.ReadSources("subdir");

        await Assert.That(result.Sources).ContainsKey("child-feed");
        await Assert.That(result.Sources).DoesNotContainKey("parent-feed");
    }
}
