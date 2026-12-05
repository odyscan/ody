using System.Text.Json;

namespace Odyssey.Npm.Scanner;

internal sealed class NpmLicenseConverter : NpmLenientConverter<string>
{
    protected override string? Read(JsonElement license) => license.ValueKind switch
    {
        JsonValueKind.String => license.GetString(),
        JsonValueKind.Object => license.StringProperty("type"),
        _ => null,
    };
}
