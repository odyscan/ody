namespace Odyssey.NuGet.Tests;

public sealed class NuGetPackageIdExtensionsTests
{
    [Test]
    [Arguments("Newtonsoft.Json", "newtonsoft.json")]
    [Arguments("FluentValidation", "fluentvalidation")]
    [Arguments("already.lower", "already.lower")]
    public async Task TryToRegistrationPathSegment_LowercasesTheIdentifier(string packageId, string expected)
    {
        await Assert.That(ToSegment(packageId)).IsEqualTo(expected);
    }

    [Test]
    public async Task TryToRegistrationPathSegment_LowercasesBeforeEncoding_SoEscapesKeepUppercaseHex()
    {
        await Assert.That(ToSegment("Some/Package")).IsEqualTo("some%2Fpackage").Because("some servers treat %2f and %2F as different paths");
    }

    [Test]
    [Arguments("../../etc/passwd", "..%2F..%2Fetc%2Fpasswd")]
    [Arguments("pkg?x=1", "pkg%3Fx%3D1")]
    [Arguments("pkg#frag", "pkg%23frag")]
    public async Task TryToRegistrationPathSegment_UrlSignificantCharacters_AreEncoded(
        string packageId, string expected)
    {
        await Assert.That(ToSegment(packageId)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task TryToRegistrationPathSegment_RelativeSegment_FailsClosed(string packageId)
    {
        var converted = packageId.TryToRegistrationPathSegment(out var segment);

        await Assert.That(converted).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    public async Task TryToRegistrationPathSegment_Null_FailsClosed()
    {
        string? packageId = null;

        var converted = packageId!.TryToRegistrationPathSegment(out var segment);

        await Assert.That(converted).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    [Arguments("../../etc/passwd")]
    [Arguments("pkg?x=1")]
    [Arguments("%2e%2e")]
    public async Task TryToRegistrationPathSegment_HostileValue_StaysOneSegment(string packageId)
    {
        var segment = ToSegment(packageId);

        var uri = new Uri($"https://api.nuget.org/v3/registration5/{segment}/index.json");

        await Assert.That(uri.Segments.Length).IsEqualTo(5);
        await Assert.That(uri.Query).IsEmpty();
        await Assert.That(uri.Fragment).IsEmpty();
    }

    private static string? ToSegment(string packageId) =>
        packageId.TryToRegistrationPathSegment(out var segment) ? segment : null;
}
