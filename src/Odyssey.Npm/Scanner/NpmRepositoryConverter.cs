using System.Text.Json;
using System.Text.RegularExpressions;

namespace Odyssey.Npm.Scanner;

internal sealed partial class NpmRepositoryConverter : NpmLenientConverter<NpmRepository>
{
    protected override NpmRepository? Read(JsonElement repository) => repository.ValueKind switch
    {
        JsonValueKind.String => new NpmRepository(null, ExpandShorthand(repository.GetString()!), null),
        JsonValueKind.Object => new NpmRepository(
            repository.StringProperty("type"),
            repository.StringProperty("url") is { } url ? ExpandShorthand(url) : null,
            repository.StringProperty("directory")),
        _ => null,
    };

    private static string ExpandShorthand(string url)
    {
        var shorthand = Shorthand().Match(url);
        if (!shorthand.Success)
            return url;

        var host = shorthand.Groups["host"].Value switch
        {
            "gitlab" => "gitlab.com",
            "bitbucket" => "bitbucket.org",
            "gist" => "gist.github.com",
            _ => "github.com",
        };
        return $"https://{host}/{shorthand.Groups["path"].Value}";
    }

    [GeneratedRegex(@"^(?:(?:(?<host>github|gitlab|bitbucket):)?(?<path>[\w.-]+/[\w.-]+)|(?<host>gist):(?<path>[\w-]+))$")]
    private static partial Regex Shorthand();
}
