using Odyssey.ConsoleUi.Output;

namespace Odyssey.ConsoleUi.Tests.Output;

public sealed class PlainTextExtensionsTests
{
    [Test]
    public async Task WithoutControlCharacters_StripsThem()
    {
        await Assert.That("lo\u001b[2Kdash\r\n".WithoutControlCharacters()).IsEqualTo("lo[2Kdash")
            .Because("a name from the scanned repository must not erase or fake a line");
    }

    [Test]
    public async Task WithoutControlCharacters_PlainText_IsTheSameString()
    {
        const string text = "npm/lodash";

        await Assert.That(text.WithoutControlCharacters()).IsSameReferenceAs(text);
    }
}
