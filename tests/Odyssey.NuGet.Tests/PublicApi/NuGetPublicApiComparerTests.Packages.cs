using System.Net;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Security;
using static Odyssey.NuGet.PublicApi.Tests.TestPackage;

namespace Odyssey.NuGet.PublicApi.Tests;

/// <summary>Which files of the two packages are compared, and what happens when they can't be.</summary>
public sealed partial class NuGetPublicApiComparerTests
{
    private static readonly byte[] WithRun = Assembly(m => m.Class("Test.Kept", "Run"));
    private static readonly byte[] WithoutRun = Assembly(m => m.Class("Test.Kept"));

    [Test]
    [Arguments("lib/netstandard2.0", "lib/net8.0", "lib/netstandard2.0")]
    [Arguments("lib/net8.0", "lib/netstandard2.0", "")]
    [Arguments("ref/net8.0", "lib/net8.0", "ref/net8.0")]
    [Arguments("lib/net8.0-android34.0", "lib/net8.0-android34.0", "lib/net8.0-android34.0")]
    public async Task CompareAsync_OneFrameworkEach_ComparesWhatOneProjectCanUse(string before, string after, string comparedFolder)
    {
        var found = await CompareAsync(With(($"{before}/Test.dll", WithRun)), With(($"{after}/Test.dll", WithoutRun)));

        await Assert.That(found.Removed.Select(r => r.File))
            .IsEquivalentTo([$"{(comparedFolder.Length == 0 ? before : comparedFolder)}/Test.dll"]);
    }

    [Test]
    public async Task CompareAsync_SeveralFrameworks_ComparesTheNewest()
    {
        var before = With(("lib/net462/Test.dll", WithRun), ("lib/net8.0/Test.dll", WithoutRun), ("lib/netstandard2.0/Test.dll", WithRun));
        var after = With(("lib/net462/Test.dll", WithoutRun), ("lib/net10.0/Test.dll", WithoutRun), ("lib/net8.0-android34.0/Test.dll", WithRun));

        await Assert.That((await CompareAsync(before, after)).Removed).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_CompatibleReferenceFolder_IsUsedBeforeANearerLibrary()
    {
        var before = With(("ref/netstandard2.0/Test.dll", WithoutRun), ("lib/net8.0/Test.dll", WithRun));

        await Assert.That((await CompareAsync(before, With(("lib/net8.0/Test.dll", WithoutRun)))).Removed).IsEmpty()
            .Because("the compiler never saw the library's extra name");
    }

    [Test]
    public async Task CompareAsync_NewestFrameworkDropped_ComparesWhatItsProjectsMoveTo()
    {
        var before = With(("lib/net8.0/Test.dll", WithRun), ("lib/netstandard2.0/Test.dll", WithoutRun));

        var found = await CompareAsync(before, With(("lib/netstandard2.0/Test.dll", WithoutRun)));

        await Assert.That(found.Removed.Select(r => r.File)).IsEquivalentTo(["lib/net8.0/Test.dll"]);
    }

    [Test]
    public async Task CompareAsync_TypeMovedToAnotherAssemblyOfThePackage_ReportsNothing()
    {
        var after = With(("lib/net8.0/Other.dll", WithRun), ("lib/net8.0/Test.dll", Assembly(m => m.Class("Test.New"))));

        await Assert.That((await CompareAsync(With(("lib/net8.0/Test.dll", WithRun)), after)).Removed).IsEmpty();
    }

    [Test]
    public async Task CompareAsync_NeverHadAssemblies_HasNothingToCompare()
    {
        var analyzers = With(("analyzers/dotnet/cs/Test.dll", WithRun));

        await Assert.That(await CompareAsync(analyzers, With(("lib/net8.0/Test.dll", WithRun)))).IsEqualTo(PublicApiComparison.None);
    }

    [Test]
    [Arguments("lib/net8.0/Test.dll", "analyzers/dotnet/cs/Test.dll", "the new version has no assemblies")]
    [Arguments("lib/Test.dll", "lib/net8.0/Test.dll", "the assemblies name no target framework")]
    [Arguments("lib/net8.0/Test.dll", "lib/Test.dll", "the assemblies name no target framework")]
    public async Task CompareAsync_AssembliesOnOneSideOnly_SaysWhy(string before, string after, string reason)
    {
        await Assert.That((await CompareAsync(With((before, WithRun)), With((after, WithRun)))).NotCompared).IsEqualTo(reason);
    }

    [Test]
    public async Task CompareAsync_NoFrameworkInCommon_SaysSo()
    {
        var found = await CompareAsync(With(("lib/net462/Test.dll", WithRun)), With(("lib/net8.0/Test.dll", WithoutRun)));

        await Assert.That(found.NotCompared).IsEqualTo("no target framework can use both versions");
        await Assert.That(found.MayRetry).IsFalse();
    }

    [Test]
    public async Task CompareAsync_DamagedAssembly_SaysWhichVersion()
    {
        var found = await CompareAsync(With(("lib/net8.0/Test.dll", [1, 2, 3, 4])), With(("lib/net8.0/Test.dll", WithRun)));

        await Assert.That(found.NotCompared).IsEqualTo("the package file of 1.0.0 could not be read");
        await Assert.That(found.MayRetry).IsFalse();
    }

    [Test]
    public async Task CompareAsync_NotAPackage_Throws()
    {
        var page = "<html>Sign in</html>"u8.ToArray();

        await Assert.That(async () => { await CompareAsync(With(("lib/net8.0/Test.dll", WithRun)), page); }).Throws<HttpRequestException>()
            .Because("a proxy's page is a failed download, which a later scan may get right");
    }

    [Test]
    public async Task CompareAsync_PackageTooBig_SaysWhichVersion()
    {
        var found = await AskAsync(_ => throw new ResponseTooLargeException("https://feed.example/", 1, 2));

        await Assert.That(found!.NotCompared).IsEqualTo("the package file of 2.0.0-Beta is over 100 MB");
    }

    [Test]
    public async Task CompareAsync_PackagesOnAnotherHost_GetNoCredential()
    {
        var sent = new List<HttpRequestMessage>();

        await AskAsync(
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(With(("lib/net8.0/Test.dll", WithRun))) },
            "https://cdn.example/packages/",
            sent);

        await Assert.That(sent.Select(r => (r.RequestUri!.Host, r.Headers.Authorization is not null)))
            .IsEquivalentTo([("feed.example", true), ("cdn.example", false), ("cdn.example", false)]);
    }

    [Test]
    public async Task CompareAsync_VersionNotOnTheFeed_GivesNull()
    {
        var asked = new List<string>();

        var found = await AskAsync(version =>
        {
            asked.Add(version);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        await Assert.That(found).IsNull();
        await Assert.That(asked).IsEquivalentTo(["2.0.0-beta"]).Because("the old package is not downloaded for nothing on every scan");
    }
}
