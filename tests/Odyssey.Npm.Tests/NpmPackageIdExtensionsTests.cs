namespace Odyssey.Npm.Tests;

public sealed class NpmPackageIdExtensionsTests
{
    [Test]
    public async Task TryToNpmRegistryPathSegment_UnscopedPackage_Unchanged()
    {
        await Assert.That(ToSegment("lodash")).IsEqualTo("lodash");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_ScopedPackage_EncodesSlashAndKeepsLeadingAt()
    {
        await Assert.That(ToSegment("@angular/core")).IsEqualTo("@angular%2Fcore");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_HyphenatedScopedPackage_EncodesSlashOnly()
    {
        await Assert.That(ToSegment("@aws-sdk/client-s3")).IsEqualTo("@aws-sdk%2Fclient-s3");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_TraversalSequence_EncodesEverySeparator()
    {
        await Assert.That(ToSegment("../../etc/passwd")).IsEqualTo("..%2F..%2Fetc%2Fpasswd");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_QueryDelimiter_IsEncoded()
    {
        await Assert.That(ToSegment("foo?x=1")).IsEqualTo("foo%3Fx%3D1");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_FragmentDelimiter_IsEncoded()
    {
        await Assert.That(ToSegment("foo#frag")).IsEqualTo("foo%23frag");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_PreEncodedSlash_IsEncodedAgainRatherThanHonoured()
    {
        await Assert.That(ToSegment("foo%2Fbar")).IsEqualTo("foo%252Fbar");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_InteriorAt_StaysEncoded()
    {
        await Assert.That(ToSegment("foo@evil")).IsEqualTo("foo%40evil");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_ScopedPackageWithSmuggledVersion_KeepsOnlyLeadingAtLiteral()
    {
        await Assert.That(ToSegment("@scope/pkg@1.0.0")).IsEqualTo("@scope%2Fpkg%401.0.0");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_EmptyId_Unchanged()
    {
        await Assert.That(ToSegment(string.Empty)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_LoneAt_RestoresToBareAt()
    {
        await Assert.That(ToSegment("@")).IsEqualTo("@");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_PreEncodedAt_IsEncodedAgainRatherThanRestored()
    {
        await Assert.That(ToSegment("%40scope/pkg")).IsEqualTo("%2540scope%2Fpkg");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_NonAscii_IsPercentEncodedAsUtf8()
    {
        await Assert.That(ToSegment("@scope/café")).IsEqualTo("@scope%2Fcaf%C3%A9");
    }

    [Test]
    public async Task TryToNpmRegistryPathSegment_EmbeddedWhitespace_IsEncoded()
    {
        await Assert.That(ToSegment("foo bar")).IsEqualTo("foo%20bar");
    }

    [Test]
    [Arguments("foo!bar", "foo%21bar")]
    [Arguments("foo(bar)", "foo%28bar%29")]
    [Arguments("foo'bar", "foo%27bar")]
    [Arguments("foo*bar", "foo%2Abar")]
    public async Task TryToNpmRegistryPathSegment_LegacySubDelimiters_AreEncoded(string id, string expected)
    {
        await Assert.That(ToSegment(id)).IsEqualTo(expected)
            .Because("encodeURIComponent leaves these literal, and the registry decodes them before lookup");
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task TryToNpmRegistryPathSegment_RelativeSegment_FailsClosed(string id)
    {
        var converted = id.TryToNpmRegistryPathSegment(out var segment);

        await Assert.That(converted).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    [Arguments("...")]
    [Arguments("..foo")]
    [Arguments("a..b")]
    public async Task TryToNpmRegistryPathSegment_DotsThatAreNotARelativeSegment_Unchanged(string id)
    {
        await Assert.That(ToSegment(id)).IsEqualTo(id);
    }

    [Test]
    [Arguments("@angular/core", "angular")]
    [Arguments("@aws-sdk/client-s3", "aws-sdk")]
    [Arguments("lodash", null)]
    [Arguments("react", null)]
    [Arguments("@/x", null)]
    [Arguments("@foo", null)]
    public async Task NpmScope_ReturnsExpectedScope(string packageId, string? expected)
    {
        await Assert.That(packageId.NpmScope()).IsEqualTo(expected);
    }

    private static string? ToSegment(string id) =>
        id.TryToNpmRegistryPathSegment(out var segment) ? segment : null;
}
