using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Tests.Scanning;

public sealed class PublicApiComparerExtensionsTests
{
    private static readonly PublicApiComparison Answer = new([], ["Old is obsolete"]);

    private static readonly ConfiguredSource[] Sources =
    [
        Source(ScanSourceType.GitHubReleases, "github", ecosystem: string.Empty),
        Source(ScanSourceType.NuGet, "first"),
        Source(ScanSourceType.NuGet, "second"),
        Source(ScanSourceType.NuGet, "third"),
    ];

    private readonly CapturingLogger _logger = new();

    [Test]
    public async Task FirstAnswerAsync_FirstRegistryFails_AsksTheNextWithItsOwnToken()
    {
        var comparer = new Comparer(token => token == "first" ? throw new HttpRequestException("down") : Answer);

        var found = await comparer.FirstAnswerAsync(Sources, "1.0.0", "2.0.0", _logger, LogLevel.Warning, CancellationToken.None);

        await Assert.That(found).IsSameReferenceAs(Answer);
        await Assert.That(comparer.Asked).IsEquivalentTo(
            [("https://first.test", "first"), ("https://second.test", "second")], CollectionOrdering.Matching);
        await Assert.That(_logger.Warnings).Count().IsEqualTo(1);
    }

    [Test]
    public async Task FirstAnswerAsync_NoRegistryServesBoth_IsNull()
    {
        var comparer = new Comparer(_ => null);

        var found = await comparer.FirstAnswerAsync(Sources, "1.0.0", "2.0.0", _logger, LogLevel.Warning, CancellationToken.None);

        await Assert.That(found).IsNull();
        await Assert.That(comparer.Asked).Count().IsEqualTo(3);
    }

    [Test]
    public async Task FirstAnswerAsync_CancelledDuringARegistry_ThrowsAndAsksNoOther()
    {
        using var scan = new CancellationTokenSource();
        var comparer = new Comparer(_ =>
        {
            scan.Cancel();
            return null;
        });

        await Assert.That(async () =>
        {
            await comparer.FirstAnswerAsync(Sources, "1.0.0", "2.0.0", _logger, LogLevel.Warning, scan.Token);
        }).Throws<OperationCanceledException>();
        await Assert.That(comparer.Asked).Count().IsEqualTo(1);
    }

    private static ConfiguredSource Source(ScanSourceType type, string token, string ecosystem = "nuget") =>
        new(type, $"https://{token}.test", "Package", Ecosystem: ecosystem)
        {
            Credential = new AuthCredential(token, CredentialScheme.BearerToken),
        };

    private sealed class Comparer(Func<string, PublicApiComparison?> answer) : IPublicApiComparer
    {
        public string Ecosystem => "nuget";

        public List<(string Url, string Token)> Asked { get; } = [];

        public Task<PublicApiComparison?> CompareAsync(
            SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken)
        {
            var token = registrySource.Credential.Token!;
            Asked.Add((registrySource.Url, token));
            return Task.FromResult(answer(token));
        }
    }
}
