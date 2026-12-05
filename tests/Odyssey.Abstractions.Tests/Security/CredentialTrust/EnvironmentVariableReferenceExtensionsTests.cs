using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Tests.Security.CredentialTrust;

public sealed class EnvironmentVariableReferenceExtensionsTests
{
    private static Func<string, string?> Lookup(params (string Name, string? Value)[] entries)
    {
        var map = entries.ToDictionary(e => e.Name, e => e.Value, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out var value) ? value : null;
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithNoReferences_ReturnsValueUnchanged()
    {
        var resolved = "plain-token".ResolveEnvironmentReferences(Lookup());

        await Assert.That(resolved).IsEqualTo("plain-token");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithBraceSyntax_SubstitutesValue()
    {
        var resolved = "${NPM_TOKEN}".ResolveEnvironmentReferences(Lookup(("NPM_TOKEN", "secret")));

        await Assert.That(resolved).IsEqualTo("secret");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithPercentSyntax_SubstitutesValue()
    {
        var resolved = "%NUGET_PAT%".ResolveEnvironmentReferences(Lookup(("NUGET_PAT", "secret")));

        await Assert.That(resolved).IsEqualTo("secret");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithEmbeddedReference_SubstitutesInPlace()
    {
        var resolved = "prefix-${TOKEN}-suffix".ResolveEnvironmentReferences(Lookup(("TOKEN", "abc")));

        await Assert.That(resolved).IsEqualTo("prefix-abc-suffix");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithUnsetVariable_ReturnsNull()
    {
        var resolved = "${MISSING}".ResolveEnvironmentReferences(Lookup());

        await Assert.That(resolved).IsNull();
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithEmptyVariable_ReturnsNull()
    {
        var resolved = "${BLANK}".ResolveEnvironmentReferences(Lookup(("BLANK", "")));

        await Assert.That(resolved).IsNull();
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithLiteralPercentButNoReference_ReturnsValueUnchanged()
    {
        var resolved = "50%discount".ResolveEnvironmentReferences(Lookup());

        await Assert.That(resolved).IsEqualTo("50%discount");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_WithEmptyValue_ReturnsEmpty()
    {
        var resolved = string.Empty.ResolveEnvironmentReferences(Lookup());

        await Assert.That(resolved).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ResolveEnvironmentReferences_BraceSyntax_LeavesPercentLiteralUntouched()
    {
        var resolved = "tok%en%value".ResolveEnvironmentReferences(Lookup(), EnvironmentReferenceSyntax.Brace);

        await Assert.That(resolved).IsEqualTo("tok%en%value")
            .Because("npm only reads ${}, so a literal %word% in a secret survives");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_PercentSyntax_LeavesBraceLiteralUntouched()
    {
        var resolved = "p${ass}word".ResolveEnvironmentReferences(Lookup(), EnvironmentReferenceSyntax.Percent);

        await Assert.That(resolved).IsEqualTo("p${ass}word")
            .Because("NuGet only reads %%, so a literal ${word} in a password survives");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_BraceSyntax_StillResolvesBraceReference()
    {
        var resolved = "${TOKEN}".ResolveEnvironmentReferences(
            Lookup(("TOKEN", "secret")), EnvironmentReferenceSyntax.Brace);

        await Assert.That(resolved).IsEqualTo("secret");
    }

    [Test]
    public async Task ResolveEnvironmentReferences_PercentSyntax_StillResolvesPercentReference()
    {
        var resolved = "%TOKEN%".ResolveEnvironmentReferences(
            Lookup(("TOKEN", "secret")), EnvironmentReferenceSyntax.Percent);

        await Assert.That(resolved).IsEqualTo("secret");
    }
}
