using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.NuGet.Scanner;

/// <summary>A URL as one caller asks one feed for it, so one user's private feed read is never served to another.</summary>
internal readonly record struct NuGetFeedRequest(string ServiceIndexUrl, AuthCredential Credential, string Url);
