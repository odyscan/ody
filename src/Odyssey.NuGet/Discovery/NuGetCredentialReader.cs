using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.NuGet.Discovery;

/// <summary>Finds a feed's credential in the scanned tree's nuget.config files and the user config.</summary>
/// <remarks>
/// Unlike <see cref="NuGetConfigReader"/>, it reads configs outside the repository first, in full; the nearest
/// in-tree config gets a turn only when none declares a credential. Secrets are never stored, and an encrypted
/// password is not decrypted.
/// </remarks>
public sealed class NuGetCredentialReader : IFeedCredentialReader
{
    private const string ClearTextPasswordKey = "ClearTextPassword";
    private const string EncryptedPasswordKey = "Password";
    private const string UsernameKey = "Username";

    private readonly ILogger _logger;
    private readonly Func<string, string?> _environmentLookup;
    private readonly FeedCredentialSearch<IReadOnlyList<ParsedConfig>> _search;

    public NuGetCredentialReader(
        IFileSystem fileSystem,
        CredentialTrustPolicy trustPolicy,
        ILogger<NuGetCredentialReader> logger,
        string? userConfigDirectory = null,
        Func<string, string?>? environmentLookup = null)
    {
        _logger = logger;
        _environmentLookup = environmentLookup ?? Environment.GetEnvironmentVariable;
        _search = new(
            new CredentialConfigWalk<CredentialTiers<IReadOnlyList<ParsedConfig>>>(
                fileSystem,
                NuGetConfigPrimitives.ConfigFileNames,
                () => fileSystem.UserNuGetConfigPaths(NuGetConfigPrimitives.DefaultUserConfigDirectory(userConfigDirectory)),
                files => Index(files, logger),
                logger),
            trustPolicy,
            FindForHost,
            static _ => null,
            EnvironmentReferenceSyntax.Percent,
            logger);
    }

    public string Ecosystem => NuGetEcosystem.Key;

    public CredentialScheme PromptScheme => CredentialScheme.BasicPassword;

    private sealed record ParsedConfig(
        string Path,
        XDocument Document,
        bool RepositoryOwned,
        Dictionary<string, string> Sources,
        HashSet<string> Disabled)
    {
        public IEnumerable<KeyValuePair<string, string>> EnabledSources =>
            Sources.Where(source => !Disabled.Contains(source.Key));
    }

    /// <summary>
    /// Resolves the credential for <paramref name="feedUrl"/>, walking configs up from <paramref name="startDirectory"/>.
    /// Reports nothing declared when no config has one, its variable is unset or the password is encrypted, and a
    /// refusal when the host has not earned a declared credential. <paramref name="trustRoot"/> is required: a
    /// default that trusts every host would hand out credentials.
    /// </summary>
    public CredentialResolution Resolve(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot) =>
        _search.Resolve(startDirectory, feedUrl, trustRoot);

    /// <summary>
    /// The credential the developer's own configs declare for <paramref name="feedUrl"/>, to offer at a prompt, or
    /// null when none is usable. Stricter than <see cref="Resolve"/> since the result may be saved and reused: the
    /// repository's configs are never read, and the config holding the credential must name the feed. NuGet would
    /// pair a user credential with a source only the repository names.
    /// </summary>
    public SuggestedCredential? Suggest(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot) =>
        _search.Suggest(startDirectory, feedUrl, trustRoot);

    private static HashSet<string> HostsVouchedFor(IEnumerable<ParsedConfig> configs) =>
        configs
            .SelectMany(config => config.EnabledSources)
            .Select(source => Uri.TryCreate(source.Value, UriKind.Absolute, out var uri) ? uri.IdnHost : string.Empty)
            .Where(host => host.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static CredentialTiers<IReadOnlyList<ParsedConfig>> Index(
        IReadOnlyList<CredentialConfigFile> files, ILogger? logger)
    {
        var configs = new List<ParsedConfig>();

        foreach (var (path, content, repositoryOwned) in files)
        {
            try
            {
                var document = XDocument.Parse(content);
                configs.Add(new ParsedConfig(
                    path,
                    document,
                    repositoryOwned,
                    document.ParsePackageSources(),
                    document.ParseDisabledSourceKeys()));
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to parse nuget.config '{Path}'; skipping it.", path);
            }
        }

        IReadOnlyList<ParsedConfig> outOfRepo = [.. configs.Where(config => !config.RepositoryOwned)];
        return new(outOfRepo, [.. configs.Where(config => config.RepositoryOwned).Take(1)], HostsVouchedFor(outOfRepo));
    }

    private CredentialDeclaration? FindForHost(IReadOnlyList<ParsedConfig> tier, string feedUrl) =>
        tier.Select(config => FindIn(config, feedUrl)).FirstOrDefault(declared => declared is not null);

    private CredentialDeclaration? FindIn(ParsedConfig config, string feedUrl)
    {
        if (SourceNameFor(config, feedUrl) is not { } sourceName
            || FindCredentialElement(config, sourceName) is not { } credentialElement)
        {
            return null;
        }

        var entries = credentialElement.Elements("add").LastWinsByKeyAttribute();

        if (entries.TryGetValue(ClearTextPasswordKey, out var clearText))
        {
            return new CredentialDeclaration(config.Path, clearText, () => BuildBasic(clearText, entries, sourceName));
        }

        if (entries.ContainsKey(EncryptedPasswordKey))
        {
            return new CredentialDeclaration(config.Path, string.Empty, () =>
            {
                _logger.LogWarning(
                    "nuget.config credential for source '{Source}' uses an encrypted Password, which is not supported; using the feed without a credential. Use ClearTextPassword set from an environment variable instead.",
                    sourceName);
                return AuthCredential.None;
            });
        }

        return new CredentialDeclaration(config.Path, string.Empty, () => AuthCredential.None);
    }

    private static string? SourceNameFor(ParsedConfig config, string feedUrl) =>
        config.EnabledSources
            .Where(source => UrlMatches(source.Value, feedUrl))
            .Select(source => source.Key)
            .FirstOrDefault();

    private static XElement? FindCredentialElement(ParsedConfig config, string sourceName) =>
        config.Document.Descendants("packageSourceCredentials")
            .Elements()
            .FirstOrDefault(el => string.Equals(
                XmlConvert.DecodeName(el.Name.LocalName), sourceName, StringComparison.OrdinalIgnoreCase));

    private AuthCredential BuildBasic(string clearText, IReadOnlyDictionary<string, string> entries, string sourceName)
    {
        var resolved = clearText.ResolveEnvironmentReferences(_environmentLookup, EnvironmentReferenceSyntax.Percent);
        if (string.IsNullOrEmpty(resolved))
        {
            _logger.LogWarning(
                "nuget.config credential for source '{Source}' uses an environment variable that is not set; using the feed without a credential.",
                sourceName);
            return AuthCredential.None;
        }

        return new AuthCredential(resolved, CredentialScheme.BasicPassword, ResolveUsername(entries, sourceName));
    }

    private string ResolveUsername(IReadOnlyDictionary<string, string> entries, string sourceName)
    {
        if (!entries.TryGetValue(UsernameKey, out var username))
        {
            return string.Empty;
        }

        var resolved = username.ResolveEnvironmentReferences(_environmentLookup, EnvironmentReferenceSyntax.Percent);
        if (resolved is null)
        {
            _logger.LogWarning(
                "nuget.config Username for source '{Source}' uses an environment variable that is not set; sending an empty username.",
                sourceName);
            return string.Empty;
        }

        return resolved;
    }

    /// <summary>NuGet compares source URLs ignoring case, the path included.</summary>
    private static bool UrlMatches(string configUrl, string feedUrl) =>
        string.Equals(configUrl.TrimEnd('/'), feedUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
