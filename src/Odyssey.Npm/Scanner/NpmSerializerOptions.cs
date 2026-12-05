using System.Text.Json;

namespace Odyssey.Npm.Scanner;

internal static class NpmSerializerOptions
{
    internal static readonly JsonSerializerOptions Default = new()
    {
        PropertyNameCaseInsensitive = true
    };
}
