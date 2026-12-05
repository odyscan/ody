using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmConfigReaderTests
{
    [Test]
    public async Task ReadSources_WithNoNpmrc_ReturnsNpmjsDefault()
    {
        var reader = new NpmConfigReader(new FakeFileSystem(new Dictionary<string, string>()), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
        await Assert.That(result.ScopedRegistries).IsEmpty();
    }

    [Test]
    public async Task ReadSources_WithGlobalRegistry_HonorsIt()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry=https://registry.company.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.company.com");
        await Assert.That(result.ReadFailed).IsFalse();
    }

    [Test]
    public async Task ReadSources_WithScopedRegistry_HonorsIt()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "@acme:registry=https://npm.acme.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.ScopedRegistries).ContainsKey("@acme");
        await Assert.That(result.ScopedRegistries["@acme"]).IsEqualTo("https://npm.acme.com");
    }

    [Test]
    public async Task ReadSources_WithScopedRegistryUpperCase_StoresLowercasedScope()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "@ACME:registry=https://npm.acme.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.ScopedRegistries).ContainsKey("@acme");
        await Assert.That(result.ResolveUrl("@acme/widgets")).IsEqualTo("https://npm.acme.com");
    }

    [Test]
    public async Task ReadSources_IgnoresCommentsAndBlankLines()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = """
                ; a semicolon comment
                # a hash comment

                registry=https://registry.company.com
                //registry.company.com/:_authToken=${TOKEN}
                always-auth=true
                """
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.company.com");
        await Assert.That(result.ScopedRegistries).IsEmpty();
    }

    [Test]
    public async Task ReadSources_StripsSurroundingQuotesFromValue()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry=\"https://registry.company.com\""
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.company.com");
    }

    [Test]
    public async Task ReadSources_StripsSurroundingSingleQuotesFromValue()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry='https://registry.company.com'"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.company.com");
    }

    [Test]
    [Arguments("\"https://registry.company.com")]
    [Arguments("https://registry.company.com\"")]
    [Arguments("'https://registry.company.com")]
    [Arguments("https://registry.company.com'")]
    public async Task ReadSources_WithAQuoteOnOneSideOnly_KeepsTheValueAsWritten(string value)
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = $"registry={value}"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo(value);
    }

    [Test]
    public async Task ReadSources_WithAnEmptyQuotedValue_FallsBackToDefault()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry=\"\""
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
    }

    [Test]
    public async Task ReadSources_WithALineThatHasNoEquals_StillReadsTheRest()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = """
                always-auth
                registry=https://registry.company.com
                """
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.company.com");
    }

    [Test]
    public async Task ReadSources_WithAnEmptyScopeName_IgnoresTheLine()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "@:registry=https://npm.acme.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.ScopedRegistries).IsEmpty();
    }

    [Test]
    public async Task ReadSources_WithNestedNpmrc_CloserConfigWins()
    {
        var files = new Dictionary<string, string>
        {
            ["a/.npmrc"] = "registry=https://parent.example.com",
            ["a/b/.npmrc"] = "registry=https://child.example.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources("a/b");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://child.example.com");
    }

    [Test]
    public async Task ReadSources_SingleSegmentRelativeRoot_StillReadsRepoRootConfig()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "@acme:registry=https://npm.acme.internal",
            ["subdir/.npmrc"] = "registry=https://child.example.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources("subdir");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://child.example.com").Because("the .npmrc one level up must still be read even though the root has no parent in its text");
        await Assert.That(result.ResolveUrl("@acme/widget")).IsEqualTo("https://npm.acme.internal");
    }

    [Test]
    public async Task ReadSources_DoesNotInterpolateEnvironmentVariables()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry=https://${HOST}/feed"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://${HOST}/feed");
    }

    [Test]
    public async Task ReadSources_ChildDefaultRegistry_DoesNotShadowParentScopedRegistry()
    {
        var files = new Dictionary<string, string>
        {
            ["a/.npmrc"] = "@acme:registry=https://npm.acme.internal",
            ["a/b/.npmrc"] = "registry=https://registry.npmjs.org"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources("a/b");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://registry.npmjs.org").Because("dropping the parent's scope would send @acme/* to the public registry (dependency confusion)");
        await Assert.That(result.ResolveUrl("@acme/widget")).IsEqualTo("https://npm.acme.internal");
    }

    [Test]
    public async Task ReadSources_NearerScopedRegistry_OverridesFartherForSameScope()
    {
        var files = new Dictionary<string, string>
        {
            ["a/.npmrc"] = "@acme:registry=https://npm.acme.far",
            ["a/b/.npmrc"] = "@acme:registry=https://npm.acme.near"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources("a/b");

        await Assert.That(result.ResolveUrl("@acme/widget")).IsEqualTo("https://npm.acme.near");
    }

    [Test]
    public async Task ReadSources_WhenOnlyConfigUnreadable_FallsBackToDefault()
    {
        var files = new Dictionary<string, string>
        {
            [".npmrc"] = "registry=https://registry.company.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files, unreadable: new HashSet<string> { ".npmrc" }), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo(NpmEcosystem.DefaultRegistryUrl);
        await Assert.That(result.ScopedRegistries).IsEmpty();
        await Assert.That(result.ReadFailed).IsTrue();
    }

    [Test]
    public async Task ReadSources_WhenDistantAncestorUnreadable_KeepsNearerPrivateScope()
    {
        var files = new Dictionary<string, string>
        {
            ["a/.npmrc"] = "registry=https://distant.example.com",
            ["a/b/.npmrc"] = "@acme:registry=https://npm.acme.internal"
        };
        var reader = new NpmConfigReader(
            new FakeFileSystem(files, unreadable: new HashSet<string> { "a/.npmrc" }), NullLogger<NpmConfigReader>.Instance);

        var result = reader.ReadSources("a/b");

        await Assert.That(result.ResolveUrl("@acme/widget")).IsEqualTo("https://npm.acme.internal").Because("losing the nearer file's scope would send @acme/* to the public registry (dependency confusion)");
    }

    [Test]
    public async Task ReadSources_WithUserConfigScopedRegistry_HonorsItAsLowestPrecedence()
    {
        var files = new Dictionary<string, string>
        {
            ["home/.npmrc"] = "@acme:registry=https://npm.acme.internal\nregistry=https://user.example.com",
            [".npmrc"] = "registry=https://repo.example.com"
        };
        var reader = new NpmConfigReader(new FakeFileSystem(files), NullLogger<NpmConfigReader>.Instance, userConfigDirectory: "home");

        var result = reader.ReadSources(".");

        await Assert.That(result.DefaultRegistry).IsEqualTo("https://repo.example.com").Because("a scope set only in ~/.npmrc, outside the repository, is common on Windows");
        await Assert.That(result.ResolveUrl("@acme/widget")).IsEqualTo("https://npm.acme.internal");
    }
}
