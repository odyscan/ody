namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// One config file a credential reader may read. <c>Content</c> is the raw text and may hold secrets.
/// <c>RepositoryOwned</c> is the verdict of <see cref="RepositoryTrustRoot.IsRepositoryOwned"/>, not a location:
/// on an unanchored scan a walked file counts as the repository's.
/// </summary>
public readonly record struct CredentialConfigFile(string Path, string Content, bool RepositoryOwned)
{
    public override string ToString() =>
        $"{nameof(CredentialConfigFile)} {{ {nameof(Path)} = {Path}, {nameof(RepositoryOwned)} = {RepositoryOwned} }}";
}
