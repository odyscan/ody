using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.NuGet.Scanner.Tests.Fakes;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed partial class NuGetVersionDetectorTests
{
    internal static NuGetVersionMetadata MakeVersion(string version, DateTime? publishedAt = null) =>
        new(
            Version: version,
            PublishedAt: publishedAt,
            IsPrerelease: version.Contains('-'),
            IsListed: true,
            IsDeprecated: false,
            DeprecationMessage: null,
            AlternatePackageId: string.Empty,
            LicenseExpression: null,
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );

    internal static NuGetVersionDetector CreateDetector(INuGetServiceIndex serviceIndex) =>
        new(serviceIndex, NullLogger<NuGetVersionDetector>.Instance);

    internal static SourceDescriptor MakeSource(string packageId = "FluentValidation") =>
        new(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: packageId);

    internal static ScanContext MakeContext(string? afterVersion = null, bool includePrerelease = false) =>
        new("FluentValidation", afterVersion, IncludePrerelease: includePrerelease);

    private static JsonObject? Bag(VersionInfo version) =>
        JsonNode.Parse(version.Metadata!) as JsonObject;

    [Test]
    public async Task DetectVersionsAsync_WithValidSource_ReturnsVersionInfoList()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("11.0.0"),
            MakeVersion("12.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(2);
    }

    [Test]
    public async Task DetectVersionsAsync_WithNullPackageId_ReturnsEmptyListWithoutCallingServiceIndex()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: null);

        var result = (await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
        await Assert.That(serviceIndex.LastUrl).IsNull();
    }

    [Test]
    public async Task DetectVersionsAsync_WithEmptyPackageId_ReturnsEmptyList()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: "  ");

        var result = (await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_WithAfterVersion_StillReturnsTheOlderVersions()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("9.0.0"),
            MakeVersion("10.0.0"),
            MakeVersion("11.0.0"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("10.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["9.0.0", "10.0.0", "11.0.0"]).Because("the baseline decides only what is worth enriching; older versions come back to be restated, since this response carries their current metadata");
    }

    [Test]
    public async Task DetectVersionsAsync_WithAfterVersionEqualToLatest_ReturnsThatVersionForRestatement()
    {
        var client = new FakeRegistrationClient([MakeVersion("12.0.0")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("12.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["12.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_MapsPublishedDateToReleasedAt()
    {
        var date = new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var client = new FakeRegistrationClient([MakeVersion("1.0.0", date)]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].ReleasedAt).IsEqualTo(date);
    }

    [Test]
    public async Task DetectVersionsAsync_UsesSourceUrlAsServiceIndexUrl()
    {
        var client = new FakeRegistrationClient([]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://pkgs.dev.azure.com/myorg/_packaging/myfeed/nuget/v3/index.json", AuthCredential.None, PackageId: "MyPkg");

        await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None);

        await Assert.That(serviceIndex.LastUrl).IsEqualTo(source.Url);
    }

    [Test]
    public async Task DetectVersionsAsync_UsesPackageIdFromSource()
    {
        var client = new FakeRegistrationClient([]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        await detector.DetectVersionsAsync(MakeSource("Newtonsoft.Json"), MakeContext(), CancellationToken.None);

        await Assert.That(client.LastPackageId).IsEqualTo("Newtonsoft.Json");
    }

    [Test]
    public async Task DetectVersionsAsync_ForwardsCredentialToServiceIndex()
    {
        var client = new FakeRegistrationClient([]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);
        var credential = new AuthCredential("my-pat-token", CredentialScheme.BasicPassword);
        var source = new SourceDescriptor(
            ScanSourceType.NuGet,
            "https://pkgs.dev.azure.com/org/_packaging/feed/nuget/v3/index.json",
            credential,
            PackageId: "MyPkg");

        await detector.DetectVersionsAsync(source, MakeContext(), CancellationToken.None);

        await Assert.That(serviceIndex.LastCredential).IsEqualTo(credential);
    }

    [Test]
    public async Task DetectVersionsAsync_UsesNuGetVersionComparison_NotStringComparison()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("9.9.0"),
            MakeVersion("9.10.0-beta.1"),
        ]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("9.9.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["9.9.0"]).Because("9.10.0-beta.1 is above 9.9.0 numerically, but not as strings; a string comparison would carry it as a candidate instead of dropping it");
    }

    [Test]
    public async Task DetectVersionsAsync_AnUnlistedVersionBelowTheBaseline_IsCarriedAsACandidate()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0") with { IsListed = false },
            MakeVersion("2.0.0"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        var unlisted = result.Single(v => v.Version == "1.0.0");
        await Assert.That(unlisted.IsRestatementCandidate).IsTrue();
        var nuget = JsonNode.Parse(unlisted.Metadata!)![NuGetEcosystem.Key]!.AsObject();
        await Assert.That(nuget["listed"]!.GetValue<bool>()).IsFalse().Because("unlisting is the commonest change to a published version, so it must reach the caller");
    }

    [Test]
    public async Task DetectVersionsAsync_WritesTheRegistryStandingItWasTold()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0") with { IsListed = false },
            MakeVersion("2.0.0"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(RegistryStandingBag.Of(Bag(result.Single(v => v.Version == "1.0.0"))))
            .IsEqualTo(RegistryStanding.Delisted);
        await Assert.That(RegistryStandingBag.Of(Bag(result.Single(v => v.Version == "2.0.0"))))
            .IsEqualTo(RegistryStanding.Offered).Because("the standing is in terms every ecosystem shares, so a reader needs no NuGet-specific rule");
    }

    [Test]
    public async Task DetectVersionsAsync_NeverWritesRemoved()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0") with { IsListed = false },
            MakeVersion("2.0.0"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => RegistryStandingBag.Of(Bag(v))))
            .DoesNotContain(RegistryStanding.Removed).Because("removed follows from absence, which a detector reporting what it found cannot see");
    }

    [Test]
    public async Task DetectVersionsAsync_ReportsThatItEnumeratedTheRegistry()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var detection = await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsTrue().Because("the registration response lists every version, listed or not, so absence from it means removed");
    }

    [Test]
    public async Task DetectVersionsAsync_WhenTheRegistrationResponseIsEmpty_DoesNotClaimToHaveEnumerated()
    {
        var detector = CreateDetector(new FakeServiceIndex(new FakeRegistrationClient([])));

        var detection = await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsFalse().Because("a 404 and a package with no versions look the same here, so neither means the registry offers nothing");
    }

    [Test]
    public async Task DetectVersionsAsync_WhenAVersionIsFilteredOut_DoesNotClaimToHaveEnumerated()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0"),
            MakeVersion("2.0.0-beta"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var detection = await detector.DetectVersionsAsync(
            MakeSource(), MakeContext("1.0.0"), CancellationToken.None);

        await Assert.That(detection.Enumerated).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_AnUnlistedVersionAboveTheBaseline_IsNewAndStandsDelisted()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0"),
            MakeVersion("2.0.0") with { IsListed = false },
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var detection = await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None);

        var unlisted = detection.Versions.Single(v => v.Version == "2.0.0");
        await Assert.That(unlisted.IsRestatementCandidate).IsFalse();
        await Assert.That(RegistryStandingBag.Of(Bag(unlisted))).IsEqualTo(RegistryStanding.Delisted).Because("authors often unlist a version because it is vulnerable, so a project that runs it needs it checked");
        await Assert.That(detection.Enumerated).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_FirstPoll_RecordsUnlistedVersionsToo()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0") with { IsListed = false },
            MakeVersion("2.0.0"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["1.0.0", "2.0.0"]).Because("the first scan has no baseline, so every unlisted version is new then");
    }

    [Test]
    public async Task DetectVersionsAsync_FlagsCandidatesAndLeavesNewVersionsUnflagged()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0"),
            MakeVersion("2.0.0"),
            MakeVersion("3.0.0"),
        ]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Where(v => v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["1.0.0", "2.0.0"]);
        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["3.0.0"]).Because("callers read this flag rather than redo the baseline comparison and risk a different answer");
    }

    [Test]
    public async Task DetectVersionsAsync_FeedReadFails_Throws()
    {
        var handler = new FakeCatalogHttpHandler()
            .ThrowFor(NuGetFeedJson.RegistrationIndexUrl("FluentValidation"), new HttpRequestException("connection reset"));
        var client = new NuGetRegistrationClient(TestFeed.Over(handler), NuGetFeedJson.RegistrationsBaseUrl, TestFeed.EmptyCache());
        var detector = CreateDetector(new FakeServiceIndex(client));

        await Assert.That(async () => await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None))
            .Throws<HttpRequestException>().Because("a failed read is not \"no versions\"; the caller decides whether to retry");
    }
}
