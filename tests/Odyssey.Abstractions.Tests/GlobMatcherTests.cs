using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests;

public sealed class GlobMatcherTests
{
    [Test]
    public async Task IsMatch_StarWildcard_MatchesAnyRun()
    {
        await Assert.That(GlobMatcher.IsMatch("Microsoft.*", "Microsoft.Extensions.Logging")).IsTrue();
    }

    [Test]
    public async Task IsMatch_StarWildcard_MatchesEmptyRun()
    {
        await Assert.That(GlobMatcher.IsMatch("Serilog*", "Serilog")).IsTrue();
    }

    [Test]
    public async Task IsMatch_QuestionMark_MatchesExactlyOneCharacter()
    {
        await Assert.That(GlobMatcher.IsMatch("lib?", "lib1")).IsTrue();
        await Assert.That(GlobMatcher.IsMatch("lib?", "lib")).IsFalse();
        await Assert.That(GlobMatcher.IsMatch("lib?", "lib12")).IsFalse();
    }

    [Test]
    public async Task IsMatch_IsCaseInsensitive()
    {
        await Assert.That(GlobMatcher.IsMatch("microsoft.*", "Microsoft.Extensions.Http")).IsTrue();
    }

    [Test]
    public async Task IsMatch_IsAnchoredToWholeValue()
    {
        await Assert.That(GlobMatcher.IsMatch("Extensions", "Microsoft.Extensions.Logging")).IsFalse();
    }

    [Test]
    public async Task IsMatch_ScopedNpmName_MatchesLiteralSlash()
    {
        await Assert.That(GlobMatcher.IsMatch("@types/*", "@types/node")).IsTrue();
        await Assert.That(GlobMatcher.IsMatch("@types/*", "react")).IsFalse();
    }

    [Test]
    public async Task IsMatch_NonMatchingLiteral_ReturnsFalse()
    {
        await Assert.That(GlobMatcher.IsMatch("Newtonsoft.*", "Microsoft.Extensions.Logging")).IsFalse();
    }
}
