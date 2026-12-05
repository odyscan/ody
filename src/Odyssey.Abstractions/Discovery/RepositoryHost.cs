namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// A host whose repositories can be read for discovery, listed and imported. A request names it, since a
/// self-hosted instance looks like any https URL.
/// </summary>
public enum RepositoryHost
{
    /// <summary>A repository on github.com.</summary>
    GitHub,

    /// <summary>A project on gitlab.com or a self-hosted GitLab instance.</summary>
    GitLab,

    /// <summary>A repository on bitbucket.org (Bitbucket Cloud).</summary>
    Bitbucket,

    /// <summary>A repository on Azure DevOps: dev.azure.com (Services) or a self-hosted Server.</summary>
    AzureDevOps
}
