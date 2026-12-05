using Odyssey.ConsoleUi.Theming;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ConsoleThemeTests
{
    [Test]
    public async Task ConsoleTheme_ExposesSuppliedColors()
    {
        var theme = new ConsoleTheme
        {
            CommandColor = "#111111",
            ParameterColor = "#222222",
            DimTextColor = "#333333",
            PanelLineColor = "#444444",
        };

        await Assert.That(theme.CommandColor).IsEqualTo("#111111");
        await Assert.That(theme.ParameterColor).IsEqualTo("#222222");
        await Assert.That(theme.DimTextColor).IsEqualTo("#333333");
        await Assert.That(theme.PanelLineColor).IsEqualTo("#444444");
    }
}
