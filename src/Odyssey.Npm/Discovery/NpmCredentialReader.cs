using System.Text;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>Resolves an npm registry's credential from the <c>.npmrc</c> files a scan reaches.</summary>
/// <remarks>
/// The longest registry key that prefixes the feed wins. <c>_authToken</c> (bearer) beats <c>_auth</c> (base64
/// <c>user:password</c>) at the same key. A bare top-level <c>_authToken</c> or <c>_auth</c> is npm's legacy global
/// credential: it ranks last and, bound to no host, vouches for none.
/// </remarks>
public sealed class NpmCredentialReader : IFeedCredentialReader
{
    private const string AuthTokenSuffix = ":_authToken";
    private const string BasicAuthSuffix = ":_auth";
    private const string GlobalAuthTokenKey = "_authToken";
    private const string GlobalBasicAuthKey = "_auth";

    private const string GlobalRegistryKey = "";

    private readonly ILogger _logger;
    private readonly Func<string, string?> _environmentLookup;
    private readonly FeedCredentialSearch<Dictionary<string, RegistryAuth>> _search;

    public NpmCredentialReader(
        IFileSystem fileSystem,
        CredentialTrustPolicy trustPolicy,
        ILogger<NpmCredentialReader> logger,
        string? userConfigDirectory = null,
        Func<string, string?>? environmentLookup = null)
    {
        _logger = logger;
        _environmentLookup = environmentLookup ?? Environment.GetEnvironmentVariable;
        _search = new(
            new CredentialConfigWalk<CredentialTiers<Dictionary<string, RegistryAuth>>>(
                fileSystem,
                NpmConfigPrimitives.ConfigFileNames,
                () => fileSystem.UserNpmrcPaths(NpmConfigPrimitives.DefaultUserConfigDirectory(userConfigDirectory)),
                Index,
                logger),
            trustPolicy,
            FindForHost,
            FindCatchAll,
            EnvironmentReferenceSyntax.Brace,
            logger);
    }

    public string Ecosystem => NpmEcosystem.Key;

    public CredentialScheme PromptScheme => CredentialScheme.BearerToken;

    private enum AuthKind
    {
        Token,
        Basic,
    }

    private readonly record struct AuthEntry(string Value, string Path);

    private sealed class RegistryAuth
    {
        public AuthEntry? AuthToken { get; set; }
        public AuthEntry? Auth { get; set; }
    }

    /// <summary>
    /// Resolves the credential for <paramref name="feedUrl"/> from the <c>.npmrc</c> files from
    /// <paramref name="startDirectory"/> upward, then <c>~/.npmrc</c>. A refusal (the feed's host has not earned the
    /// credential) is reported apart from nothing declared. <paramref name="trustRoot"/> decides which files are the
    /// repository's own; it is required so the default is never "trust all".
    /// </summary>
    public CredentialResolution Resolve(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot) =>
        _search.Resolve(startDirectory, feedUrl, trustRoot);

    /// <summary>
    /// The credential the developer's own <c>.npmrc</c> files declare for <paramref name="feedUrl"/>, to
    /// offer at a prompt, or null. Stricter than <see cref="Resolve"/> because the result may be saved and
    /// reused: only a host-keyed entry outside <paramref name="trustRoot"/> counts, never the global token.
    /// </summary>
    public SuggestedCredential? Suggest(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot) =>
        _search.Suggest(startDirectory, feedUrl, trustRoot);

    private static CredentialTiers<Dictionary<string, RegistryAuth>> Index(IReadOnlyList<CredentialConfigFile> files)
    {
        var outOfRepo = new Dictionary<string, RegistryAuth>(StringComparer.OrdinalIgnoreCase);
        var inRepo = new Dictionary<string, RegistryAuth>(StringComparer.OrdinalIgnoreCase);
        var hostsNamedOutOfRepo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, content, repositoryOwned) in files)
        {
            var tier = repositoryOwned ? inRepo : outOfRepo;

            foreach (var (key, value) in content.EnumerateNpmrcEntries())
            {
                if (!repositoryOwned)
                {
                    hostsNamedOutOfRepo.UnionWith(HostsNamedBy(key, value));
                }

                if (!TryParseAuthKey(key, out var registryKey, out var kind))
                {
                    continue;
                }

                if (!tier.TryGetValue(registryKey, out var auth))
                {
                    auth = new RegistryAuth();
                    tier[registryKey] = auth;
                }

                var entry = new AuthEntry(value, path);
                if (kind == AuthKind.Token)
                {
                    auth.AuthToken ??= entry;
                }
                else
                {
                    auth.Auth ??= entry;
                }
            }
        }

        return new(outOfRepo, inRepo, hostsNamedOutOfRepo);
    }

    private static IEnumerable<string> HostsNamedBy(string key, string value)
    {
        if (key.IsRegistryDeclaration() && Uri.TryCreate(value, UriKind.Absolute, out var registryUri))
        {
            yield return registryUri.IdnHost;
        }

        if (TryParseAuthKey(key, out var registryKey, out _) && HostOfRegistryKey(registryKey) is { } authHost)
        {
            yield return authHost;
        }
    }

    private static string? HostOfRegistryKey(string registryKey) =>
        registryKey.StartsWith("//", StringComparison.Ordinal)
        && Uri.TryCreate($"{Uri.UriSchemeHttps}:{registryKey}", UriKind.Absolute, out var uri)
        && uri.IdnHost.Length > 0
            ? uri.IdnHost
            : null;

    private static bool TryParseAuthKey(string key, out string registryKey, out AuthKind kind)
    {
        if (key.Equals(GlobalAuthTokenKey, StringComparison.OrdinalIgnoreCase))
        {
            (registryKey, kind) = (GlobalRegistryKey, AuthKind.Token);
            return true;
        }

        if (key.Equals(GlobalBasicAuthKey, StringComparison.OrdinalIgnoreCase))
        {
            (registryKey, kind) = (GlobalRegistryKey, AuthKind.Basic);
            return true;
        }

        if (key.EndsWith(AuthTokenSuffix, StringComparison.OrdinalIgnoreCase))
        {
            (registryKey, kind) = (NormalizeRegistryKey(key[..^AuthTokenSuffix.Length]), AuthKind.Token);
            return true;
        }

        if (key.EndsWith(BasicAuthSuffix, StringComparison.OrdinalIgnoreCase))
        {
            (registryKey, kind) = (NormalizeRegistryKey(key[..^BasicAuthSuffix.Length]), AuthKind.Basic);
            return true;
        }

        (registryKey, kind) = (GlobalRegistryKey, default);
        return false;
    }

    private CredentialDeclaration? FindForHost(Dictionary<string, RegistryAuth> registries, string feedUrl)
    {
        var normalizedFeed = NormalizeRegistryKey(StripScheme(feedUrl));
        var longestKey = registries.Keys
            .Where(key => key != GlobalRegistryKey && RegistryKeyPrefixesFeed(key, normalizedFeed))
            .MaxBy(key => key.Length);
        return longestKey is null ? null : Declare(registries[longestKey]);
    }

    private CredentialDeclaration? FindCatchAll(Dictionary<string, RegistryAuth> registries) =>
        Declare(registries.GetValueOrDefault(GlobalRegistryKey));

    private CredentialDeclaration? Declare(RegistryAuth? auth)
    {
        if (auth is null)
        {
            return null;
        }

        if (auth.AuthToken is { } token)
        {
            return new CredentialDeclaration(token.Path, token.Value, () => BuildBearer(token.Value));
        }

        var basic = auth.Auth!.Value;
        return new CredentialDeclaration(basic.Path, basic.Value, () => BuildBasic(basic.Value));
    }

    private static bool RegistryKeyPrefixesFeed(string registryKey, string normalizedFeed)
    {
        if (string.Equals(registryKey, normalizedFeed, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return normalizedFeed.StartsWith(registryKey + "/", StringComparison.OrdinalIgnoreCase);
    }

    private AuthCredential BuildBearer(string value)
    {
        var resolved = ResolveSecret(value, GlobalAuthTokenKey);
        return resolved is null
            ? AuthCredential.None
            : new AuthCredential(resolved, CredentialScheme.BearerToken);
    }

    private AuthCredential BuildBasic(string value)
    {
        var resolved = ResolveSecret(value, GlobalBasicAuthKey);
        if (resolved is null)
        {
            return AuthCredential.None;
        }

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(resolved));
        }
        catch (FormatException ex)
        {
            _logger.LogWarning(ex, ".npmrc _auth value is not valid base64; using the registry without a credential.");
            return AuthCredential.None;
        }

        var colon = decoded.IndexOf(':');
        var username = colon >= 0 ? decoded[..colon] : string.Empty;
        var password = colon >= 0 ? decoded[(colon + 1)..] : decoded;
        if (password.Length == 0)
        {
            _logger.LogWarning(".npmrc _auth value has no password; using the registry without a credential.");
            return AuthCredential.None;
        }

        return new AuthCredential(password, CredentialScheme.BasicPassword, username);
    }

    private string? ResolveSecret(string value, string kindLabel)
    {
        var resolved = value.ResolveEnvironmentReferences(_environmentLookup, EnvironmentReferenceSyntax.Brace);
        if (string.IsNullOrEmpty(resolved))
        {
            _logger.LogWarning(
                ".npmrc {Kind} uses an environment variable that is not set; using the registry without a credential.",
                kindLabel);
            return null;
        }

        return resolved;
    }

    private static string NormalizeRegistryKey(string key) => key.Trim().TrimEnd('/');

    private static string StripScheme(string url)
    {
        var schemeIndex = url.IndexOf("//", StringComparison.Ordinal);
        return schemeIndex >= 0 ? url[schemeIndex..] : url;
    }
}
