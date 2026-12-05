using System.Text.Json;
using System.Text.RegularExpressions;

namespace Odyssey.Npm.Scanner;

internal sealed partial class NpmPersonListConverter : NpmLenientConverter<List<NpmPerson>>
{
    protected override List<NpmPerson>? Read(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(Person).OfType<NpmPerson>().ToList()
            : null;

    private static NpmPerson? Person(JsonElement entry) => entry.ValueKind switch
    {
        JsonValueKind.Object => new NpmPerson(entry.StringProperty("name"), entry.StringProperty("email")),
        JsonValueKind.String => FromPersonString(entry.GetString()!),
        _ => null,
    };

    private static NpmPerson FromPersonString(string person)
    {
        var name = PersonName().Match(person).Value.Trim();
        var email = PersonEmail().Match(person);
        return new NpmPerson(name.Length > 0 ? name : null, email.Success ? email.Groups[1].Value : null);
    }

    [GeneratedRegex("^[^(<]+")]
    private static partial Regex PersonName();

    [GeneratedRegex("<([^<>]+)>")]
    private static partial Regex PersonEmail();
}
