using System.Xml.Linq;

namespace Odyssey.NuGet.Discovery;

internal static class TargetFrameworkExtensions
{
    extension(XDocument doc)
    {
        /// <summary>
        /// The <c>&lt;TargetFramework&gt;</c>, else the <c>&lt;TargetFrameworks&gt;</c> entries, that the
        /// MSBuild document declares as plain literals without a <c>Condition</c>. A conditioned or computed
        /// value is skipped, since the build may never compile for it.
        /// </summary>
        public IReadOnlyList<string> ExtractLiteralTargetFrameworks()
        {
            var single = doc.Descendants("TargetFramework")
                .FirstOrDefault(e => IsUnconditioned(e) && IsLiteralTfm(e.Value));
            if (single is not null) return [single.Value.Trim()];

            var tfms = doc.Descendants("TargetFrameworks")
                .FirstOrDefault(IsUnconditioned)?.Value;
            return tfms?
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(IsLiteralTfm)
                .ToArray() ?? [];
        }
    }

    private static bool IsLiteralTfm(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Contains("$(", StringComparison.Ordinal);

    private static bool IsUnconditioned(XElement element) =>
        element.AncestorsAndSelf().All(e => e.Attribute("Condition") is null);
}
