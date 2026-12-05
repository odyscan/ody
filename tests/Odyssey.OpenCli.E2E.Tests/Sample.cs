namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>
/// A sample repository for the E2E flows. Its seed actions hold the ecosystem's registry knowledge, so no test
/// branches on ecosystem. <paramref name="SeedNextVersion"/> adds <paramref name="ToVersion"/>, which the first
/// scan reports; <paramref name="SeedEvolvedVersion"/> adds <paramref name="EvolvedVersion"/>, which a re-scan
/// flags. <paramref name="VerifyUnchangedRescanTraffic"/> checks an unchanged re-scan's requests; null for none.
/// </summary>
internal sealed record Sample(
    string Ecosystem,
    string Package,
    string FromVersion,
    string ToVersion,
    string EvolvedVersion,
    string ManifestName,
    Action<string> Write,
    Action<HermeticRegistries> SeedNextVersion,
    Action<HermeticRegistries> SeedEvolvedVersion,
    Func<IReadOnlyList<string>, Task>? VerifyUnchangedRescanTraffic = null);
