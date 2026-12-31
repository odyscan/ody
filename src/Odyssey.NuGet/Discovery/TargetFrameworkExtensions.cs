using System.Xml.Linq;

namespace Odyssey.NuGet.Discovery;

internal static class TargetFrameworkExtensions
{
    internal const string SingleProperty = "TargetFramework";
    internal const string MultipleProperty = "TargetFrameworks";

    extension(XDocument doc)
    {
        /// <summary>
        /// The <c>&lt;TargetFramework&gt;</c>, else the <c>&lt;TargetFrameworks&gt;</c> entries, that the
        /// MSBuild document declares without a <c>Condition</c>. Empty when any of them uses a property, since the
        /// literals alone may not be what the build uses.
        /// </summary>
        public IReadOnlyList<string> ExtractLiteralTargetFrameworks()
        {
            var single = doc.UnconditionedValues(SingleProperty);
            var multiple = doc.UnconditionedValues(MultipleProperty);
            if (single.Concat(multiple).Any(MsBuildProperties.HasReference)) return [];

            return single.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) is { } tfm
                ? [tfm.Trim()]
                : TargetFrameworkResolver.SplitMonikerList(multiple.FirstOrDefault() ?? string.Empty);
        }

        private List<string> UnconditionedValues(string property) =>
            [.. doc.Descendants(property).Where(IsUnconditioned).Select(e => e.Value)];
    }

    private static bool IsUnconditioned(XElement element) =>
        element.AncestorsAndSelf().All(e => e.Attribute("Condition") is null);
}
