using System.CommandLine;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.ConsoleUi.Repl;
using TUnit.Assertions.Enums;

namespace Odyssey.ConsoleUi.Tests.Discovery;

public sealed class DiscoveryFilterOptionsTests
{
    [Test]
    public async Task TryBuildFilter_NoOptions_BuildsAnUnrestrictedFilter()
    {
        var (built, filter, _) = Build();

        await Assert.That(built).IsTrue();
        await Assert.That(filter.IsUnrestricted).IsTrue();
    }

    [Test]
    public async Task TryBuildFilter_BlankEcosystemTokens_AreDroppedAndTheRestTrimmed()
    {
        var (built, filter, _) = Build("-e", " npm ", "-e", " ", "-i", "react");

        await Assert.That(built).IsTrue();
        await Assert.That(filter.Ecosystems).IsEquivalentTo(["npm"]);
        await Assert.That(filter.IdentifierPatterns).IsEquivalentTo(["react"]);
    }

    [Test]
    public async Task TryBuildFilter_ABlankIdentifier_FailsWithAUsageError()
    {
        var (built, filter, error) = Build("--identifier", " ");

        await Assert.That(built).IsFalse();
        await Assert.That(filter).IsEqualTo(DiscoveryFilter.None);
        await Assert.That(error).StartsWith("ody discover: --identifier cannot be blank");
    }

    [Test]
    public async Task TryBuildFilter_RepeatedIdentifier_KeepsEveryPatternInTheOrderGiven()
    {
        var (built, filter, _) = Build("--identifier", "react*", "-i", "@types/*", "--name", "lodash");

        await Assert.That(built).IsTrue();
        await Assert.That(filter.IdentifierPatterns).IsEquivalentTo(["react*", "@types/*", "lodash"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TryBuildFilter_OneBlankAmongRepeatedIdentifiers_FailsWithAUsageError()
    {
        var (built, _, error) = Build("-i", "react*", "-i", " ");

        await Assert.That(built).IsFalse();
        await Assert.That(error).StartsWith("ody discover: --identifier cannot be blank");
    }

    [Test]
    [Arguments("--identifier", "react*", "-i")]
    [Arguments("-i", "react*", "-i", "--json")]
    public async Task TryBuildFilter_AnIdentifierUseWithoutAValue_FailsWithAUsageError(params string[] args)
    {
        var (built, _, error) = Build(args);

        await Assert.That(built).IsFalse()
            .Because("the parser counts values across all uses, so one use with none still parses");
        await Assert.That(error).StartsWith("ody discover: --identifier needs a value each time it is given");
    }

    [Test]
    public async Task TryBuildFilter_AnEcosystemUseWithoutAValue_FailsWithAUsageError()
    {
        var (built, _, error) = Build("-e", "npm", "nuget", "-e", "--json");

        await Assert.That(built).IsFalse();
        await Assert.That(error).StartsWith("ody discover: --ecosystem needs a value each time it is given");
    }

    [Test]
    public async Task TryBuildFilter_TheNameAlias_SetsTheIdentifier()
    {
        var (_, filter, _) = Build("--name", "@acme/*");

        await Assert.That(filter.IdentifierPatterns).IsEquivalentTo(["@acme/*"])
            .Because("the option is parsed with the REPL configuration, so a scoped npm name is not read as a response file");
    }

    private static (bool Built, DiscoveryFilter Filter, string Error) Build(params string[] args)
    {
        var options = DiscoveryFilterOptions.Create("Ecosystems.", "Identifier glob.");
        var command = new RootCommand { new Option<bool>("--json") };
        options.AddTo(command);
        var parseResult = command.Parse(args, ReplParser.CreateConfiguration());
        var error = new StringWriter();

        var built = options.TryBuildFilter(parseResult, error, "ody discover", out var filter);

        return (built, filter, error.ToString());
    }
}
