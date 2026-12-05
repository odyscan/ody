using System.Text.Json;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

/// <summary>Pins the number, since each discoverer's test carries its own literal.</summary>
public sealed class ManifestBoundsTests
{
    [Test]
    public async Task MaxDepth_IsSixtyFour()
    {
#pragma warning disable TUnitAssertions0005 // The constant is the thing under test, which this rule reads as a tautology.
        await Assert.That(ManifestBounds.MaxDepth).IsEqualTo(64);
#pragma warning restore TUnitAssertions0005
    }

    [Test]
    public async Task Json_RefusesADocumentOneLevelPastMaxDepth()
    {
        var content = new string('[', ManifestBounds.MaxDepth + 1) + new string(']', ManifestBounds.MaxDepth + 1);

        await Assert.That(() => JsonDocument.Parse(content, ManifestBounds.Json)).Throws<JsonException>();
    }

    [Test]
    public async Task Json_AdmitsADocumentAtMaxDepth()
    {
        var content = new string('[', ManifestBounds.MaxDepth) + new string(']', ManifestBounds.MaxDepth);

        using var document = JsonDocument.Parse(content, ManifestBounds.Json);

        await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.Array)
            .Because("this fails if the options lose MaxDepth and the bound later rises above System.Text.Json's default of 64");
    }
}
