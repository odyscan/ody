using System.Reflection;

namespace Odyssey.ConsoleUi.Rendering;

public static class ConsoleVersion
{
    /// <summary>
    /// Returns the assembly's informational version without the <c>+&lt;build-metadata&gt;</c> suffix,
    /// else its numeric version, else <paramref name="fallback"/>.
    /// </summary>
    public static string FromAssembly(Assembly assembly, string fallback = "unknown")
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            informational = assembly.GetName().Version?.ToString();
        }

        if (string.IsNullOrWhiteSpace(informational))
        {
            return fallback;
        }

        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? informational[..plus] : informational;
    }
}
