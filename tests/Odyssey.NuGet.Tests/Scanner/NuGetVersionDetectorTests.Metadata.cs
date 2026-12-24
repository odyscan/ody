using System.Text.Json.Nodes;
using Odyssey.NuGet.Scanner.Tests.Fakes;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed partial class NuGetVersionDetectorTests
{
    [Test]
    public async Task DetectVersionsAsync_NullableFields_AreStatedRatherThanOmitted()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var detector = CreateDetector(new FakeServiceIndex(client));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var nuget = JsonNode.Parse(result[0].Metadata!)![NuGetEcosystem.Key]!.AsObject();
        await Assert.That(nuget.ContainsKey("licenseExpression")).IsTrue();
        await Assert.That(nuget["licenseExpression"]).IsNull().Because("a null says \"no license\"; a missing key reads as \"no opinion\" and would keep a removed license");
        await Assert.That(nuget.ContainsKey("deprecationMessage")).IsTrue();
        await Assert.That(nuget["deprecationMessage"]).IsNull();
    }

    [Test]
    public async Task DetectVersionsAsync_PopulatesMetadataAsNuGetWrappedJson()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata).IsNotNull();
        await Assert.That(result[0].Metadata!.Contains("\"nuget\"")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_DoesNotWriteIsPrerelease()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0"), MakeVersion("2.0.0-beta.1")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(2);
        await Assert.That(result.Select(v => Bag(v)![NuGetEcosystem.Key]!.AsObject().ContainsKey("isPrerelease")))
            .All().Satisfy(written => written.IsFalse()).Because("readers tell a prerelease from the version string, so a stored flag could only drift from it");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataCarriesNoVulnerabilityKeys()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("isVulnerable")).IsFalse();
        await Assert.That(result[0].Metadata!.Contains("vulnerabilities")).IsFalse().Because("each vulnerability key has one writer, and it is never the scanner");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsLicenseExpression()
    {
        var meta = new NuGetVersionMetadata(
            Version: "1.0.0",
            PublishedAt: null,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: false,
            DeprecationMessage: null,
            AlternatePackageId: string.Empty,
            LicenseExpression: "Apache-2.0",
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );
        var client = new FakeRegistrationClient([meta]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("Apache-2.0")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_AnOverlongLicenseExpression_IsClamped()
    {
        var meta = MakeVersion("1.0.0") with { LicenseExpression = new string('x', MetadataBounds.MaxLicenseLength * 3) };
        var detector = CreateDetector(new FakeServiceIndex(new FakeRegistrationClient([meta])));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var nuget = Bag(result.Single())!["nuget"]!.AsObject();
        await Assert.That(nuget["licenseExpression"]!.GetValue<string>().Length)
            .IsLessThanOrEqualTo(MetadataBounds.MaxLicenseLength).Because("the license is free text, and a change report shows it");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsTargetFrameworks()
    {
        var meta = new NuGetVersionMetadata(
            Version: "1.0.0",
            PublishedAt: null,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: false,
            DeprecationMessage: null,
            AlternatePackageId: string.Empty,
            LicenseExpression: null,
            TargetFrameworks: ["net8.0", "netstandard2.0"],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );
        var client = new FakeRegistrationClient([meta]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var targetFrameworks = Bag(result[0])![NuGetEcosystem.Key]!["targetFrameworks"]!.ToJsonString();
        await Assert.That(targetFrameworks).IsEqualTo("[\"net8.0\",\"netstandard2.0\"]");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsAlternatePackageId_WhenDeprecatedWithAlternate()
    {
        var meta = new NuGetVersionMetadata(
            Version: "1.9.1",
            PublishedAt: null,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: true,
            DeprecationMessage: "Legacy",
            AlternatePackageId: "PayPalServerSDK",
            LicenseExpression: null,
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );
        var client = new FakeRegistrationClient([meta]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("PayPalServerSDK")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_OverlongAlternatePackageId_IsClamped()
    {
        var meta = MakeVersion("1.0.0") with { AlternatePackageId = new string('x', MetadataBounds.MaxPackageIdLength * 3) };
        var detector = CreateDetector(new FakeServiceIndex(new FakeRegistrationClient([meta])));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(Bag(result.Single())!["nuget"]!["alternatePackageId"]!.GetValue<string>().Length)
            .IsEqualTo(MetadataBounds.MaxPackageIdLength);
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsDependencies()
    {
        var deps = new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>
        {
            ["net8.0"] = [new NuGetPackageDependency("Microsoft.Extensions.Logging", "[8.0.0, 9.0.0)")]
        };
        var meta = new NuGetVersionMetadata(
            Version: "1.0.0",
            PublishedAt: null,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: false,
            DeprecationMessage: null,
            AlternatePackageId: string.Empty,
            LicenseExpression: null,
            TargetFrameworks: ["net8.0"],
            DependencyGroups: deps
        );
        var client = new FakeRegistrationClient([meta]);
        var serviceIndex = new FakeServiceIndex(client);
        var detector = CreateDetector(serviceIndex);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("Microsoft.Extensions.Logging")).IsTrue();
    }
}
