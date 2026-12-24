namespace Odyssey.Abstractions;

/// <summary>
/// Limits on registry text a detector writes into a version's metadata bag. The package's publisher picks
/// this text and every scan restates it, so it is clamped when read.
/// </summary>
public static class MetadataBounds
{
    /// <summary>Longest deprecation message kept. Real ones are a sentence naming a replacement.</summary>
    public const int MaxDeprecationMessageLength = 1024;

    /// <summary>Longest license kept. Real SPDX expressions are a few identifiers long.</summary>
    public const int MaxLicenseLength = 256;

    /// <summary>Longest package id kept, as long as NuGet allows one to be.</summary>
    public const int MaxPackageIdLength = 100;
}
