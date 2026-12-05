namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// The role a URL played in published metadata, most trusted first. It never stops a URL being probed,
/// but over the probe budget the least trusted kinds are dropped first.
/// </summary>
public enum UrlKind
{
    /// <summary>Such as a package's <c>repository</c> field.</summary>
    Repository,

    /// <summary>Such as a package's <c>projectUrl</c>.</summary>
    Project,

    /// <summary>Such as a package's <c>homepage</c>.</summary>
    Homepage,

    /// <summary>Such as an OpenAPI spec's <c>externalDocs</c>.</summary>
    Documentation,

    /// <summary>Such as an OpenAPI spec's <c>info.contact.url</c>.</summary>
    Company,

    /// <summary>Any other URL, probed as a plain page.</summary>
    Other,
}
