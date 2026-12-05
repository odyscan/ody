using System.Diagnostics;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Security;

public sealed class UriPathSegmentExtensionsTests
{
    [Test]
    [Arguments("lodash", "lodash")]
    [Arguments("foo?x=1", "foo%3Fx%3D1")]
    [Arguments("Newtonsoft.Json", "Newtonsoft.Json")]
    public async Task TryToUrlPathSegment_UsableValue_ReturnsTrueAndTheEncodedSegment(
        string value, string expected)
    {
        var usable = value.TryToUrlPathSegment(out var segment);

        await Assert.That(usable).IsTrue();
        await Assert.That(segment).IsEqualTo(expected);
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task TryToUrlPathSegment_RelativeSegment_ReturnsFalseWithoutThrowing(string value)
    {
        var usable = value.TryToUrlPathSegment(out var segment);

        await Assert.That(usable).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    public async Task TryToUrlPathSegment_Null_ReturnsFalseRatherThanThrowing()
    {
        string? value = null;

        await Assert.That(value!.TryToUrlPathSegment(out var segment)).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task IsUsableAsUrlPathSegment_RelativeSegment_IsFalse(string value)
    {
        await Assert.That(value.IsUsableAsUrlPathSegment).IsFalse();
    }

    [Test]
    [Arguments("...")]
    [Arguments("..foo")]
    [Arguments("foo..")]
    [Arguments("a..b")]
    [Arguments("Newtonsoft.Json")]
    [Arguments(".npmrc")]
    public async Task IsUsableAsUrlPathSegment_DotsThatAreNotARelativeSegment_IsTrue(string value)
    {
        await Assert.That(value.IsUsableAsUrlPathSegment).IsTrue();
    }

    [Test]
    [Arguments("..", "https://feed.example.com/index.json")]
    [Arguments("%2E%2E", "https://feed.example.com/index.json")]
    [Arguments("%2e%2e", "https://feed.example.com/index.json")]
    public async Task Uri_DropsEveryEncodingOfARelativeSegment_WhichIsWhyTheGuardRejects(
        string segment, string expected)
    {
        var uri = new Uri($"https://feed.example.com/registry/{segment}/index.json");

        await Assert.That(uri.AbsoluteUri).IsEqualTo(expected)
            .Because("Uri decodes %2E before removing dot segments, so the guard refuses '..' rather than escaping it; if this fails, escaping becomes an option");
    }

    [Test]
    [Arguments("src/app/package.json", "src/app/package.json")]
    [Arguments("release/1.0", "release/1.0")]
    [Arguments("main", "main")]
    [Arguments("", "")]
    public async Task ToUrlPath_SeparatorsStayLiteral(string value, string expected)
    {
        await Assert.That(value.ToUrlPath()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("dir/foo?x=1/file.json", "dir/foo%3Fx%3D1/file.json")]
    [Arguments("a b/c#d", "a%20b/c%23d")]
    [Arguments("%2e%2e/%2e%2e/victim", "%252e%252e/%252e%252e/victim")]
    [Arguments("a\\b/c", "a%5Cb/c")]
    public async Task ToUrlPath_EncodesEachComponentButNotTheSeparators(string value, string expected)
    {
        await Assert.That(value.ToUrlPath()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("../../etc/passwd")]
    [Arguments("a/../b")]
    [Arguments("./b")]
    [Arguments("..")]
    public async Task ToUrlPath_AnyRelativeComponent_Throws(string value)
    {
        await Assert.That(() => value.ToUrlPath()).Throws<ArgumentException>();
        await Assert.That(value.IsUsableAsUrlPath).IsFalse();
    }

    [Test]
    [Arguments("%2e%2e/%2e%2e/victim/private/file.json")]
    [Arguments("sub/%2E%2E/%2E%2E/victim")]
    [Arguments("a\\..\\..\\victim")]
    public async Task ToUrlPath_HostileValue_CannotEscapeItsPrefix(string value)
    {
        var uri = new Uri($"https://raw.githubusercontent.com/owner/repo/main/{value.ToUrlPath()}");

        await Assert.That(uri.AbsoluteUri).StartsWith("https://raw.githubusercontent.com/owner/repo/main/");
    }

    [Test]
    public async Task IsUsableAsUrlPathSegment_Null_IsFalse()
    {
        string? value = null;

        await Assert.That(value!.IsUsableAsUrlPathSegment).IsFalse()
            .Because("a check written as `value is not (\".\" or \"..\")` is true of null, which would wave it through");
        await Assert.That(value!.IsUsableAsUrlPath).IsFalse();
    }

    [Test]
    public async Task TryToUrlPathSegment_Null_FailsClosed()
    {
        string? value = null;

        var converted = value!.TryToUrlPathSegment(out var segment);

        await Assert.That(converted).IsFalse();
        await Assert.That(segment).IsEmpty();
    }

    [Test]
    [Arguments("src/main/manifest.json", "src/main/manifest.json")]
    [Arguments("release/1.0", "release/1.0")]
    [Arguments("%2e%2e/victim", "%252e%252e/victim")]
    public async Task TryToUrlPath_UsableValue_EncodesPerComponent(string value, string expected)
    {
        var converted = value.TryToUrlPath(out var path);

        await Assert.That(converted).IsTrue();
        await Assert.That(path).IsEqualTo(expected);
    }

    [Test]
    [Arguments("../../etc/passwd")]
    [Arguments("a/../b")]
    [Arguments("./b")]
    public async Task TryToUrlPath_RelativeComponent_FailsClosed(string value)
    {
        var converted = value.TryToUrlPath(out var path);

        await Assert.That(converted).IsFalse();
        await Assert.That(path).IsEmpty();
    }

    [Test]
    public async Task RefusingViaThePredicate_IsCounted()
    {
        using var rejections = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.UnsafeIdentifierRejections);
        using var activity = new Activity("test").Start();

        _ = "..".IsUsableAsUrlPathSegment;

        await Assert.That(rejections.Sum(m => m.Value)).IsEqualTo(1)
            .Because("some callers refuse by reading the predicate alone, and must still be counted");
        await Assert.That(activity.GetTagItem("odyssey.identifier.rejected") as bool?).IsTrue();
    }

    [Test]
    public async Task AcceptingAnOrdinaryIdentifier_IsNotCounted()
    {
        using var rejections = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.UnsafeIdentifierRejections);
        using var activity = new Activity("test").Start();

        _ = "Newtonsoft.Json".IsUsableAsUrlPathSegment;

        await Assert.That(rejections).IsEmpty();
        await Assert.That(activity.GetTagItem("odyssey.identifier.rejected")).IsNull();
    }
}
