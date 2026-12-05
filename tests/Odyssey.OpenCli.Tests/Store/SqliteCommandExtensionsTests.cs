using Microsoft.Data.Sqlite;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class SqliteCommandExtensionsTests
{
    [Test]
    public async Task BindInList_MultipleValues_BindsOneParameterPerValue()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();

        var fragment = command.BindInList("$v", new[] { "1.0.0", "2.0.0", "3.0.0" });

        await Assert.That(fragment).IsEqualTo("$v0, $v1, $v2");
        await Assert.That(command.Parameters.Count).IsEqualTo(3);
        await Assert.That(command.Parameters["$v0"].Value).IsEqualTo("1.0.0");
        await Assert.That(command.Parameters["$v2"].Value).IsEqualTo("3.0.0");
    }

    [Test]
    public async Task BindInList_EmptyValues_Throws()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();

        await Assert.That(() => command.BindInList("$v", Array.Empty<string>()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task BindInList_PrefixWithoutSigil_Throws()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();

        await Assert.That(() => command.BindInList("v", new[] { "1.0.0" }))
            .Throws<ArgumentException>()
            .Because("without the sigil SQLite reads the placeholders as column names");
    }

    [Test]
    public async Task BindInList_BlankPrefix_Throws()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();

        await Assert.That(() => command.BindInList("  ", new[] { "1.0.0" }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task BindInList_Guids_BindsCanonicalPersistedForm()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var fragment = command.BindInList("$id", new[] { first, second });

        await Assert.That(fragment).IsEqualTo("$id0, $id1");
        await Assert.That(command.Parameters["$id0"].Value).IsEqualTo(first.ToString("D"));
        await Assert.That(command.Parameters["$id1"].Value).IsEqualTo(second.ToString("D"));
    }

    [Test]
    public async Task BindInList_TwoListsOnOneCommand_KeepParametersDistinct()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        using var command = connection.CreateCommand();

        var versions = command.BindInList("$v", new[] { "1.0.0", "2.0.0" });
        var ids = command.BindInList("$id", new[] { Guid.NewGuid() });

        await Assert.That(versions).IsEqualTo("$v0, $v1");
        await Assert.That(ids).IsEqualTo("$id0");
        await Assert.That(command.Parameters.Count).IsEqualTo(3);
    }
}
