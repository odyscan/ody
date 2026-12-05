using Odyssey.Npm.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorRestatementTests
{
    [Test]
    public async Task DetectVersionsAsync_WithAfterVersion_OnlyTheNewerVersionIsFetched()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result[0].Version).IsEqualTo("3.0.0");
        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["3.0.0", "1.0.0", "2.0.0"]);

        var documentFetches = handler.RequestLog.Count(r => r.Url.Contains("lodash/", StringComparison.Ordinal));
        await Assert.That(documentFetches).IsEqualTo(1).Because("a candidate must cost no extra request");
    }

    [Test]
    [Arguments("""{"name":"lodash","dist-tags":{},"versions":{}}""")]
    [Arguments("""{"name":"lodash","dist-tags":{}}""")]
    public async Task DetectVersionsAsync_WithAfterVersion_APackumentWithNoVersionsHasNoCandidates(string packument)
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", packument, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result).IsEmpty();
    }

    [Test]
    public async Task DetectVersionsAsync_WithAfterVersionEqualToLatest_ReturnsItForRestatement()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "4.17.21",
            versions: ["4.17.21"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("4.17.21"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["4.17.21"]).Because("nothing is new, so the held version comes back thin: the usual repeat scan");
    }

    [Test]
    public async Task DetectVersionsAsync_CandidateCarriesDeprecationFromTheAbbreviatedPackument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"],
            deprecations: [("1.0.0", "no longer supported")]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        var deprecated = result.Single(v => v.Version == "1.0.0");
        var npm = Bag(deprecated)![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm["isDeprecated"]!.GetValue<bool>()).IsTrue();
        await Assert.That(npm["deprecationMessage"]!.GetValue<string>()).IsEqualTo("no longer supported");
    }

    [Test]
    public async Task DetectVersionsAsync_VersionAwaitingMetadata_ComesBackWithItsWholeDocument()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.0.0", MakeVersionDocumentJson("1.0.0", license: "MIT"));
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        var awaited = result.Single(v => v.Version == "1.0.0");
        await Assert.That(awaited.IsRestatementCandidate).IsTrue();
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(awaited))).IsTrue();
        await Assert.That(NpmVersionMetadataBag.License(Bag(awaited))).IsEqualTo("MIT");
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(result.Single(v => v.Version == "2.0.0")))).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_VersionAwaitingMetadataThatTheRegistryDoesNotList_IsNotFetched()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["0.5.0"] };

        await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None);

        await Assert.That(FetchedVersions(handler)).DoesNotContain("0.5.0");
    }

    [Test]
    public async Task DetectVersionsAsync_VersionAwaitingMetadataAboveTheFloor_ComesBackAsNew()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", MakeVersionDocumentJson("2.0.0"));
        var detector = CreateDetector(handler);
        var context = MakeContext("1.0.0") with { VersionsAwaitingMetadata = ["2.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => v.Version == "2.0.0").IsRestatementCandidate).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_AwaitedDocumentMissing_KeepsTheThinCandidate()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        var awaited = result.Single(v => v.Version == "1.0.0");
        await Assert.That(awaited.IsRestatementCandidate).IsTrue();
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(awaited))).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_AwaitedDocumentUnreadable_KeepsTheThinCandidateAndTheScan()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/1.0.0", """{"name":"lodash","version":"1.0.0","deprecated":false}""")
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => !v.IsRestatementCandidate).Version).IsEqualTo("3.0.0").Because("an unreadable baseline costs only its comparison, not the scan");
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(result.Single(v => v.Version == "1.0.0")))).IsFalse();
    }

    [Test]
    public async Task DetectVersionsAsync_AwaitedDocumentTimesOut_KeepsTheThinCandidateAndTheScan()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .TimeOut("lodash/1.0.0")
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var logger = new CapturingLogger<NpmVersionDetector>();
        var detector = CreateDetector(handler, logger);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        var result = (await detector.DetectVersionsAsync(MakeSource(), context, CancellationToken.None)).Versions;

        await Assert.That(result.Single(v => !v.IsRestatementCandidate).Version).IsEqualTo("3.0.0");
        await Assert.That(NpmVersionMetadataBag.IsComplete(Bag(result.Single(v => v.Version == "1.0.0")))).IsFalse();
        await Assert.That(logger.Warnings.Any(w => w.Contains("'lodash@1.0.0'", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_NewVersionDocumentTimesOut_FailsTheScan()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "3.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .TimeOut("lodash/3.0.0");
        var detector = CreateDetector(handler);

        await Assert.That(async () => await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None))
            .Throws<TaskCanceledException>();
    }

    [Test]
    public async Task DetectVersionsAsync_CancelledDuringAwaitedDocument_StopsTheScan()
    {
        using var cts = new CancellationTokenSource();
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .CancelDuring("lodash/1.0.0", cts);
        var detector = CreateDetector(handler);
        var context = MakeContext("2.0.0") with { VersionsAwaitingMetadata = ["1.0.0"] };

        await Assert.That(async () => await detector.DetectVersionsAsync(MakeSource(), context, cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task DetectVersionsAsync_FlagsCandidatesAndLeavesNewVersionsUnflagged()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0", "3.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/3.0.0", MakeVersionDocumentJson("3.0.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Where(v => v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["1.0.0", "2.0.0"]).Because("the detector owns the split, so callers need not work it out again");
        await Assert.That(result.Where(v => !v.IsRestatementCandidate).Select(v => v.Version))
            .IsEquivalentTo(["3.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_CandidateBagCarriesNothingButDeprecation()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        var npm = Bag(result.Single(v => v.Version == "1.0.0"))![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm.Select(p => p.Key))
            .IsEquivalentTo(["isDeprecated", "deprecationMessage"]).Because("bags merge per key, so an empty value here would clear a field an earlier scan read");
    }

    [Test]
    public async Task DetectVersionsAsync_AnOverlongDeprecationMessage_IsClamped()
    {
        var huge = new string('x', MetadataBounds.MaxDeprecationMessageLength * 3);
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"],
            deprecations: [("1.0.0", huge)]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        var npm = Bag(result.Single(v => v.Version == "1.0.0"))![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm["deprecationMessage"]!.GetValue<string>().Length)
            .IsLessThanOrEqualTo(MetadataBounds.MaxDeprecationMessageLength).Because("the message is free text from the package author, written again on every scan");
    }

    [Test]
    public async Task DetectVersionsAsync_AnOverlongLicense_IsClamped()
    {
        var json = MakePackumentJson(("1.0.0", null, null, new string('x', MetadataBounds.MaxLicenseLength * 3)));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var npm = Bag(result.Single())![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm["license"]!.GetValue<string>().Length).IsLessThanOrEqualTo(MetadataBounds.MaxLicenseLength).Because("the license is free text too, and a change report shows it");
    }

    [Test]
    public async Task DetectVersionsAsync_AnOverlongDeprecationMessageOnANewVersion_IsClamped()
    {
        var json = MakePackumentJson(("1.0.0", null, new string('x', MetadataBounds.MaxDeprecationMessageLength * 3), null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var npm = Bag(result.Single())![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm["deprecationMessage"]!.GetValue<string>().Length)
            .IsEqualTo(MetadataBounds.MaxDeprecationMessageLength);
    }

    [Test]
    public async Task DetectVersionsAsync_UndeprecatedCandidate_StatesTheNullMessageRatherThanOmittingIt()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        var npm = Bag(result.Single(v => v.Version == "1.0.0"))![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm["isDeprecated"]!.GetValue<bool>()).IsFalse();
        await Assert.That(npm.ContainsKey("deprecationMessage")).IsTrue().Because("bags merge per key, so an omitted message would leave the old one beside isDeprecated:false");
        await Assert.That(npm["deprecationMessage"]).IsNull();
    }

    [Test]
    public async Task DetectVersionsAsync_WhenDeprecationLandsAfterTheFirstScan_TheNextScanSeesIt()
    {
        var beforeJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var firstScan = (await CreateDetector(new FakeNpmHttpHandler()
                .AddResponse("lodash", beforeJson, acceptContains: "vnd.npm.install-v1+json"))
            .DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(Deprecated(firstScan.Single(v => v.Version == "1.0.0"))).IsFalse();

        var afterJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"],
            deprecations: [("1.0.0", "critical bug, upgrade to 2.x")]);
        var secondHandler = new FakeNpmHttpHandler()
            .AddResponse("lodash", afterJson, acceptContains: "vnd.npm.install-v1+json");
        var secondScan = (await CreateDetector(secondHandler)
            .DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(Deprecated(secondScan.Single(v => v.Version == "1.0.0"))).IsTrue();

        await Assert.That(FetchedVersions(secondHandler)).IsEmpty().Because("nothing was published in between: one abbreviated packument, no version documents");
    }

    [Test]
    public async Task DetectVersionsAsync_StableOnly_CarriesPrereleasesBelowTheFloor()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0-beta.1", "2.0.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json");
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("2.0.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Select(v => v.Version)).IsEquivalentTo(["1.0.0-beta.1", "2.0.0"]);
    }

    [Test]
    public async Task DetectVersionsAsync_UsesNpmSemVerComparison_NotLexicographic()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "9.10.0",
            versions: ["9.10.0"]);
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/9.10.0", MakeVersionDocumentJson("9.10.0"));
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("9.9.0"), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(1).Because("9.10.0 is above 9.9.0 numerically, but '9.10.0' sorts below '9.9.0' as text");
        await Assert.That(result[0].Version).IsEqualTo("9.10.0");
    }
}
