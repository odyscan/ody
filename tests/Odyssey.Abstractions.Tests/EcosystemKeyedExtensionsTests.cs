namespace Odyssey.Abstractions.Tests;

public sealed class EcosystemKeyedExtensionsTests
{
    [Test]
    public async Task ByEcosystem_LooksUpIgnoringCase()
    {
        var npm = new Part("npm");

        var byEcosystem = new[] { npm, new Part("nuget") }.ByEcosystem();

        await Assert.That(byEcosystem["NPM"]).IsSameReferenceAs(npm);
    }

    [Test]
    public async Task ByEcosystem_TwoForOneEcosystem_ThrowsNamingIt()
    {
        Part[] parts = [new("npm"), new("NPM")];

        await Assert.That(() => parts.ByEcosystem())
            .Throws<InvalidOperationException>()
            .WithMessageContaining("'npm'");
    }

    private sealed class Part(string ecosystem) : IEcosystemKeyed
    {
        public string Ecosystem => ecosystem;
    }
}
