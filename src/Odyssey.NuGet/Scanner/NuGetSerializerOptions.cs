using System.Text.Json;

namespace Odyssey.NuGet.Scanner;

internal static class NuGetSerializerOptions
{
    internal static readonly JsonSerializerOptions Default = new()
    {
        PropertyNameCaseInsensitive = true
    };
}
