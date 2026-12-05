using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

public sealed class NuGetConfigReader(IFileSystem fileSystem, ILogger<NuGetConfigReader> logger)
{
    /// <summary>
    /// Parses the <c>nuget.config</c> nearest to <paramref name="repoRoot"/>, walking upward. Returns a
    /// nuget.org-only map when none is found or reading it fails.
    /// </summary>
    public NuGetSourceMap ReadSources(string repoRoot)
    {
        try
        {
            var configContent = fileSystem
                .EnumerateConfigContentsUpward(repoRoot, NuGetConfigPrimitives.ConfigFileNames).FirstOrDefault();
            return configContent is null ? new NuGetSourceMap() : ParseConfig(configContent);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "Failed to read a nuget.config at or above '{Root}'; using the default nuget.org source.", repoRoot);
            return new NuGetSourceMap { ReadFailed = true };
        }
    }

    private static NuGetSourceMap ParseConfig(string xml)
    {
        var doc = XDocument.Parse(xml);
        var sources = doc.ParsePackageSources();

        return new NuGetSourceMap
        {
            Sources = sources,
            PackageMappings = ParsePackageSourceMappings(doc, sources),
        };
    }

    /// <summary>Flattens <c>&lt;packageSourceMapping&gt;</c> to a package pattern → source URL map.</summary>
    private static Dictionary<string, string> ParsePackageSourceMappings(
        XDocument doc, IReadOnlyDictionary<string, string> sources)
    {
        var mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sourceEl in doc.Descendants("packageSourceMapping").SelectMany(m => m.Elements("packageSource")))
        {
            var sourceName = (string?)sourceEl.Attribute("key");
            if (sourceName is null || !sources.TryGetValue(sourceName, out var url))
                continue;

            foreach (var pkg in sourceEl.Elements("package"))
            {
                var pattern = (string?)pkg.Attribute("pattern");
                if (!string.IsNullOrEmpty(pattern))
                    mappings[pattern] = url;
            }
        }

        return mappings;
    }
}
