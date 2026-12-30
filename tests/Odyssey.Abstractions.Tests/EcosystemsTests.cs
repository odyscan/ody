namespace Odyssey.Abstractions.Tests;

public sealed class EcosystemsTests
{
    private static readonly Ecosystems Facts = new([
        new StubEcosystem("indexed", "Indexed", ["indexed.example"], StringComparer.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase),
        new StubEcosystem("unindexed", null, ["unindexed.example"]),
    ]);

    [Test]
    public async Task AnEcosystemWithNoOsvName_IsNotOsvIndexed_ThoughItsFeedIsPublic()
    {
        const string feed = "https://registry.unindexed.example/";

        await Assert.That(Facts.IsPublicFeed("unindexed", feed)).IsTrue();
        await Assert.That(Facts.IsOsvIndexed("unindexed")).IsFalse();
        await Assert.That(Facts.IsOsvEligible("unindexed", feed)).IsFalse()
            .Because("an ecosystem may register for its public registry alone; OSV must then never be asked about it");
        await Assert.That(Facts.OsvIndexed).IsEquivalentTo(["indexed"]);
    }

    [Test]
    public async Task OsvName_ForAnEcosystemOsvDoesNotIndex_Throws()
    {
        await Assert.That(() => Facts.OsvName("unindexed")).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Get_AnUnregisteredEcosystem_Throws()
    {
        await Assert.That(Facts.Get("INDEXED").Ecosystem).IsEqualTo("indexed");
        await Assert.That(() => Facts.Get("unregistered")).Throws<InvalidOperationException>()
            .Because("an ecosystem no engine registered must not fall back to another one's facts");
    }

    [Test]
    public async Task VersionComparer_IsTheEngines_OrExactForAnUnregisteredEcosystem()
    {
        await Assert.That(Facts.VersionComparer("indexed")).IsEqualTo(StringComparer.OrdinalIgnoreCase);
        await Assert.That(Facts.VersionComparer("unregistered")).IsEqualTo(StringComparer.Ordinal)
            .Because("a REST API registers no facts, yet its scans still compare versions");
    }

    [Test]
    public async Task IdentifierComparer_IsTheEngines_OrExactForAnUnregisteredEcosystem()
    {
        await Assert.That(Facts.IdentifierComparer("indexed")).IsEqualTo(StringComparer.OrdinalIgnoreCase);
        await Assert.That(Facts.IdentifierComparer("unregistered")).IsEqualTo(StringComparer.Ordinal);
    }

    private sealed class StubEcosystem(
        string key,
        string? osvName,
        IReadOnlyList<string> domains,
        StringComparer? versionComparer = null,
        StringComparer? identifierComparer = null) : IEcosystem
    {
        public string Ecosystem => key;

        public string? OsvName => osvName;

        public IReadOnlyList<string> PublicRegistryDomains => domains;

        public string DefaultRegistryUrl => $"https://registry.{domains[0]}";

        public string RegistrySourceName => $"{key} Registry";

        public StringComparer VersionComparer => versionComparer ?? StringComparer.Ordinal;

        public StringComparer IdentifierComparer => identifierComparer ?? StringComparer.Ordinal;
    }
}
