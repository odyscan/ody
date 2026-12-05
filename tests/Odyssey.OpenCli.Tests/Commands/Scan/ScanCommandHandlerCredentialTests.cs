using System.Text.Json;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common;
using static Odyssey.OpenCli.Tests.Commands.Scan.ScanCommandHandlerFixture;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

public sealed class ScanCommandHandlerCredentialTests : IDisposable
{
    private readonly ScanCommandHandlerFixture _fixture = new();
    private readonly string _repoRoot;
    private readonly SqliteLocalStore _localStore;
    private readonly FakeEnrichmentDiscoverer _enrichmentDiscoverer;

    public ScanCommandHandlerCredentialTests()
    {
        _repoRoot = _fixture.RepoRoot;
        _localStore = _fixture.LocalStore;
        _enrichmentDiscoverer = _fixture.EnrichmentDiscoverer;
    }

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task Run_CredentialWithheld_TextOutputNamesTheHostTheDeclaringFileAndTheRemedy()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");
        WriteRepoNuGetConfig();

        var (exit, stdout, _) = await InvokeAsync(OutputFormat.Text);

        await Assert.That(exit).IsEqualTo(ExitCodes.Success)
            .Because("a non-zero exit would let a hostile fork break the build by adding a .npmrc");
        await Assert.That(stdout).Contains("credential not sent")
            .Because("the gate's stderr warning is easy to miss, so the result must show the anonymous poll");
        await Assert.That(stdout).Contains("feed.test");
        await Assert.That(stdout).Contains("nuget.config");
        await Assert.That(stdout).Contains("ody trust add feed.test");
        await Assert.That(stdout).Contains("Acme.Widgets");
    }

    [Test]
    public async Task Run_CredentialWithheld_JsonEnvelopeCarriesTheDenialAndFlagsTheIntegration()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");
        WriteRepoNuGetConfig();

        var (_, stdout, _) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;

        var denials = root.GetProperty("credentialDenials");
        await Assert.That(denials.GetArrayLength()).IsEqualTo(1);
        await Assert.That(denials[0].GetProperty("host").GetString()).IsEqualTo("feed.test");
        await Assert.That(denials[0].GetProperty("configFile").GetString()).Contains("nuget.config");
        await Assert.That(denials[0].GetProperty("reason").GetString())
            .IsEqualTo(CredentialTrustDenialReasons.UntrustedHost);
        await Assert.That(denials[0].GetProperty("identifiers")[0].GetString()).IsEqualTo("Acme.Widgets");

        await Assert.That(root.GetProperty("results")[0].GetProperty("credentialWithheld").GetBoolean()).IsTrue();
        await Assert.That(root.GetProperty("summary").GetProperty("credentialDenied").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Run_NothingWithheld_SaysNothingAboutCredentials()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");

        var (_, text, _) = await InvokeAsync(OutputFormat.Text);
        var (_, json, _) = await InvokeAsync(OutputFormat.Json);

        await Assert.That(text).DoesNotContain("credential not sent");
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("credentialDenials").GetArrayLength()).IsEqualTo(0);
        await Assert.That(document.RootElement.GetProperty("results")[0]
            .GetProperty("credentialWithheld").GetBoolean()).IsFalse();
    }

    [Test]
    public async Task Run_OneFeedDeniedAndAnotherAllowed_FlagsOnlyTheDeniedIntegration()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");
        await SeedAsync("nuget", "Public.Package", "2.0.0",
            feedUrl: "https://public.test/v3/index.json");
        WriteRepoNuGetConfig();

        var (_, stdout, _) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        var byIdentifier = root.GetProperty("results").EnumerateArray()
            .ToDictionary(r => r.GetProperty("identifier").GetString()!, r => r.GetProperty("credentialWithheld").GetBoolean());

        await Assert.That(byIdentifier["Acme.Widgets"]).IsTrue();
        await Assert.That(byIdentifier["Public.Package"]).IsFalse()
            .Because("with only one seeded integration, a bug setting the flag on every result would ship green");
        await Assert.That(root.GetProperty("summary").GetProperty("credentialDenied").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Run_TwoDeniedFeedsOnOneHost_AreOneReportNamingBothIntegrations()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");
        await SeedAsync("nuget", "Acme.Gadgets", "2.0.0",
            feedUrl: "https://feed.test/v3/other.json");
        WriteRepoNuGetConfigWithTwoFeedsOnOneHost();

        var (_, stdout, _) = await InvokeAsync(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var denials = document.RootElement.GetProperty("credentialDenials");

        await Assert.That(denials.GetArrayLength()).IsEqualTo(1).Because("trust is granted per host");
        await Assert.That(denials[0].GetProperty("host").GetString()).IsEqualTo("feed.test");
        var identifiers = denials[0].GetProperty("identifiers").EnumerateArray()
            .Select(i => i.GetString() ?? string.Empty).ToList();
        await Assert.That(identifiers).IsEquivalentTo(new[] { "Acme.Gadgets", "Acme.Widgets" });
    }

    [Test]
    public async Task Run_TwoDeniedFeedsOnOneHost_NameTheSameDeclaringFileEveryRun()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0");
        await SeedAsync("nuget", "Acme.Gadgets", "2.0.0",
            feedUrl: "https://feed.test/v3/other.json");
        WriteRepoNuGetConfigWithTwoFeedsOnOneHost();

        var configFiles = new List<string?>();
        for (var run = 0; run < 3; run++)
        {
            var (_, stdout, _) = await InvokeAsync(OutputFormat.Json);
            using var document = JsonDocument.Parse(stdout);
            configFiles.Add(document.RootElement
                .GetProperty("credentialDenials")[0].GetProperty("configFile").GetString());
        }

        await Assert.That(configFiles.Distinct()).Count().IsEqualTo(1)
            .Because("the denials come from a ConcurrentDictionary, so the pick must not depend on their order");
    }

    [Test]
    public async Task Run_UnresolvedPrivateFeedPackage_DiscoversItsEnrichmentSourcesWithTheFeedCredential()
    {
        await _localStore.InitializeAsync(CancellationToken.None);
        await SeedAsync("nuget", "Acme.Widgets", "1.0.0",
            feedUrl: $"https://{TrustedFeedHost}/v3/index.json");
        File.WriteAllText(Path.Combine(_repoRoot, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="https://{TrustedFeedHost}/v3/index.json" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="ClearTextPassword" value="feed-secret" />
                </acme>
              </packageSourceCredentials>
            </configuration>
            """);

        await InvokeAsync(OutputFormat.Json);

        await Assert.That(_enrichmentDiscoverer.LastCredential?.Token).IsEqualTo("feed-secret");
    }

    /// <summary>
    /// Two package sources on one host, both credentialed, so the scan produces two denied feeds that have to
    /// collapse into a single per-host report.
    /// </summary>
    private void WriteRepoNuGetConfigWithTwoFeedsOnOneHost() =>
        File.WriteAllText(Path.Combine(_repoRoot, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="https://feed.test/v3/index.json" />
                <add key="acmeOther" value="https://feed.test/v3/other.json" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="ClearTextPassword" value="repo-secret" />
                </acme>
                <acmeOther>
                  <add key="ClearTextPassword" value="repo-secret" />
                </acmeOther>
              </packageSourceCredentials>
            </configuration>
            """);

    /// <summary>A credential the repository's own config declares for feed.test, a host off the allowlist.</summary>
    private void WriteRepoNuGetConfig() =>
        File.WriteAllText(Path.Combine(_repoRoot, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="acme" value="https://feed.test/v3/index.json" />
              </packageSources>
              <packageSourceCredentials>
                <acme>
                  <add key="ClearTextPassword" value="repo-secret" />
                </acme>
              </packageSourceCredentials>
            </configuration>
            """);

    private Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(
        OutputFormat format, bool noEnrichment = false, DiscoveryFilter? filter = null) =>
        _fixture.InvokeAsync(format, noEnrichment, filter);

    private Task<InventoryEntry> SeedAsync(
        string ecosystem, string name, string version, bool tracked = true,
        string feedUrl = "https://feed.test/v3/index.json") =>
        _fixture.SeedAsync(ecosystem, name, version, tracked, feedUrl);
}
