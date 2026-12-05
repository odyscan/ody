namespace Odyssey.Abstractions.Advisories;

public static class TransitiveReportSummary
{
    public static string Build(string identifier, string version, int advisoryCount) =>
        $"The lock files resolve {identifier} {version} through another dependency, and {advisoryCount} "
        + $"security {(advisoryCount == 1 ? "advisory affects" : "advisories affect")} it.";
}
