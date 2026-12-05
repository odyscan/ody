using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests;

public sealed class DiscoveryFilterTests
{
    [Test]
    public async Task None_IsUnrestricted()
    {
        await Assert.That(DiscoveryFilter.None.IsUnrestricted).IsTrue();
        await Assert.That(DiscoveryFilter.None.Matches("nuget", "Serilog")).IsTrue();
    }

    [Test]
    public async Task IsUnrestricted_WithOnlyEcosystemsOrOnlyAPattern_IsFalse()
    {
        await Assert.That(new DiscoveryFilter(["npm"], null).IsUnrestricted).IsFalse();
        await Assert.That(new DiscoveryFilter([], "react*").IsUnrestricted).IsFalse();
    }

    [Test]
    public async Task IncludesEcosystem_EmptyScope_IncludesEverything()
    {
        var filter = new DiscoveryFilter([], null);

        await Assert.That(filter.IncludesEcosystem("nuget")).IsTrue();
        await Assert.That(filter.IncludesEcosystem("npm")).IsTrue();
    }

    [Test]
    public async Task IncludesEcosystem_ScopedAndCaseInsensitive()
    {
        var filter = new DiscoveryFilter(["npm"], null);

        await Assert.That(filter.IncludesEcosystem("NPM")).IsTrue();
        await Assert.That(filter.IncludesEcosystem("nuget")).IsFalse();
    }

    [Test]
    public async Task Matches_RequiresBothAxes()
    {
        var filter = new DiscoveryFilter(["nuget"], "Microsoft.*");

        await Assert.That(filter.Matches("nuget", "Microsoft.Extensions.Http")).IsTrue();
        await Assert.That(filter.Matches("nuget", "Serilog")).IsFalse();
        await Assert.That(filter.Matches("npm", "Microsoft.Extensions.Http")).IsFalse();
    }

    [Test]
    public async Task Matches_NameOnlyScope_IgnoresEcosystem()
    {
        var filter = new DiscoveryFilter([], "@types/*");

        await Assert.That(filter.Matches("npm", "@types/node")).IsTrue();
        await Assert.That(filter.Matches("nuget", "@types/node")).IsTrue();
        await Assert.That(filter.Matches("npm", "react")).IsFalse();
    }

    [Test]
    public async Task Constructor_NullOrBlankPatterns_AreDropped()
    {
        string? none = null;

        await Assert.That(new DiscoveryFilter([], none).IdentifierPatterns).IsEmpty();
        await Assert.That(new DiscoveryFilter([], null).IdentifierPatterns).IsEmpty();
        await Assert.That(new DiscoveryFilter([], " ", "react*", "").IdentifierPatterns).IsEquivalentTo(["react*"]);
        await Assert.That(new DiscoveryFilter(["npm"], none).Matches("npm", "react")).IsTrue();
    }

    [Test]
    public async Task Matches_SeveralPatterns_MatchesWhenAnyPatternMatches()
    {
        var filter = new DiscoveryFilter(["npm"], "react*", "@types/*");

        await Assert.That(filter.Matches("npm", "react-dom")).IsTrue();
        await Assert.That(filter.Matches("npm", "@types/node")).IsTrue();
        await Assert.That(filter.Matches("npm", "lodash")).IsFalse();
        await Assert.That(filter.Matches("nuget", "react-dom")).IsFalse();
    }

    [Test]
    public async Task Equals_SameListsBuiltSeparately_IsEqual()
    {
        var first = new DiscoveryFilter(["npm", "nuget"], "react*", "Microsoft.*");
        var second = new DiscoveryFilter(["npm", "nuget"], "react*", "Microsoft.*");

        await Assert.That(first).IsEqualTo(second);
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
    }

    [Test]
    public async Task Equals_DifferentLists_IsNotEqual()
    {
        var filter = new DiscoveryFilter(["npm"], "react*");

        await Assert.That(filter).IsNotEqualTo(new DiscoveryFilter(["nuget"], "react*"));
        await Assert.That(filter).IsNotEqualTo(new DiscoveryFilter(["npm"], "vue*"));
        await Assert.That(filter).IsNotEqualTo(new DiscoveryFilter(["npm"], "react*", "vue*"));
    }

    [Test]
    public async Task Constructor_CallerChangesItsListsAfterwards_FilterKeepsItsScope()
    {
        List<string> ecosystems = ["npm"];
        List<string?> patterns = ["react*"];
        var filter = new DiscoveryFilter(ecosystems, patterns);

        ecosystems.Add("nuget");
        patterns.Add("Serilog");

        await Assert.That(filter.IncludesEcosystem("nuget")).IsFalse();
        await Assert.That(filter.Matches("npm", "Serilog")).IsFalse();
    }

    [Test]
    public async Task Equals_NoneAndAnEmptyFilter_AreEqual()
    {
        await Assert.That(new DiscoveryFilter([], [])).IsEqualTo(DiscoveryFilter.None);
    }

    [Test]
    public async Task Equals_PatternsDifferingOnlyByBlanks_AreEqual()
    {
        await Assert.That(new DiscoveryFilter(["npm"], "react*", " ", null))
            .IsEqualTo(new DiscoveryFilter(["npm"], "react*"));
    }

    [Test]
    public async Task Equals_SameItemsInAnotherOrderOrCase_IsNotEqual()
    {
        var filter = new DiscoveryFilter(["npm", "nuget"], null);

        await Assert.That(filter).IsNotEqualTo(new DiscoveryFilter(["nuget", "npm"], null));
        await Assert.That(filter).IsNotEqualTo(new DiscoveryFilter(["NPM", "nuget"], null));
    }

    [Test]
    public async Task With_CallerChangesTheListsItAssigned_FilterKeepsItsScopeAndHash()
    {
        List<string> ecosystems = ["npm"];
        List<string> patterns = ["react*", " "];
        var filter = DiscoveryFilter.None with { Ecosystems = ecosystems, IdentifierPatterns = patterns };
        var hash = filter.GetHashCode();

        ecosystems.Add("nuget");
        patterns.Add("Serilog");

        await Assert.That(filter.IncludesEcosystem("nuget")).IsFalse();
        await Assert.That(filter.IdentifierPatterns).IsEquivalentTo(["react*"]);
        await Assert.That(filter.GetHashCode()).IsEqualTo(hash);
    }

    [Test]
    public async Task Lists_CannotBeChangedThroughACast()
    {
        var filter = new DiscoveryFilter(["npm"], "react*");

        await Assert.That(filter.Ecosystems is ICollection<string> { IsReadOnly: true }).IsTrue();
        await Assert.That(filter.IdentifierPatterns is ICollection<string> { IsReadOnly: true }).IsTrue();
    }

    [Test]
    public async Task Constructor_NullEcosystems_Throws()
    {
        await Assert.That(() => new DiscoveryFilter(null!, null)).Throws<ArgumentNullException>();
    }
}
