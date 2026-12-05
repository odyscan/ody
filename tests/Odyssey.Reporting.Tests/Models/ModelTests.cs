using System.Diagnostics.CodeAnalysis;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests.Models;

public sealed class ModelTests
{
    [Test]
    [SuppressMessage("Usage", "TUnitAssertions0005:Assert.That(...) should not be used with a constant value")]
    public async Task Severity_HasCorrectValues()
    {
        await Assert.That((int)Severity.Low).IsEqualTo(0);
        await Assert.That((int)Severity.Medium).IsEqualTo(1);
        await Assert.That((int)Severity.High).IsEqualTo(2);
        await Assert.That((int)Severity.Critical).IsEqualTo(3);

        var severityValues = Enum.GetValues<Severity>();
        await Assert.That(severityValues.Length).IsEqualTo(4);
    }

    [Test]
    public async Task ChangeReportMetadata_WithEmptyArrays_CreatesInstance()
    {
        var metadata = new ChangeReportMetadata(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

        await Assert.That(metadata.BreakingChanges).IsEmpty();
        await Assert.That(metadata.Deprecations).IsEmpty();
        await Assert.That(metadata.NewFeatures).IsEmpty();
        await Assert.That(metadata.MigrationSteps).IsEmpty();
    }

    [Test]
    public async Task ChangeReportMetadata_WithPopulatedArrays_CreatesInstance()
    {
        var metadata = new ChangeReportMetadata(
            new[] { "Breaking change 1" },
            Array.Empty<string>(),
            new[] { "New feature" },
            Array.Empty<string>());

        await Assert.That(metadata.BreakingChanges.Length).IsEqualTo(1);
        await Assert.That(metadata.NewFeatures.Length).IsEqualTo(1);
    }

    [Test]
    public async Task ChangeReportResult_WithValidData_CreatesInstance()
    {
        var summary = "Test summary";
        var severity = Severity.High;
        var metadata = new ChangeReportMetadata(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

        var result = new ChangeReportResult(summary, severity, metadata);

        await Assert.That(result.Summary).IsEqualTo(summary);
        await Assert.That(result.Severity).IsEqualTo(severity);
        await Assert.That(result.Metadata).IsEqualTo(metadata);
    }

    [Test]
    public async Task ReportRequest_WithVersionChangelogs_CreatesInstance()
    {
        var integrationName = "TestIntegration";
        var ecosystem = "npm";
        var fromVersion = "1.0.0";
        var toVersion = "2.0.0";
        var versionChangelogs = new List<VersionChangelog> { new("1.5.0", DateTime.UtcNow, [], null) };

        var request = new ReportRequest(integrationName, ecosystem, fromVersion, toVersion, versionChangelogs);

        await Assert.That(request.IntegrationName).IsEqualTo(integrationName);
        await Assert.That(request.Ecosystem).IsEqualTo(ecosystem);
        await Assert.That(request.FromVersion).IsEqualTo(fromVersion);
        await Assert.That(request.ToVersion).IsEqualTo(toVersion);
        await Assert.That(request.VersionChangelogs.Count).IsEqualTo(1);
    }
}
