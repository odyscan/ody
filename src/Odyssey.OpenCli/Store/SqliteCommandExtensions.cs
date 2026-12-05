using Microsoft.Data.Sqlite;

namespace Odyssey.OpenCli.Store;

internal static class SqliteCommandExtensions
{
    extension(SqliteCommand command)
    {
        /// <summary>
        /// Binds each value as its own parameter and returns the <c>"$id0, $id1"</c> fragment for an <c>IN (...)</c>
        /// clause, so values never enter the SQL text. Skip the query rather than pass empty <paramref name="values"/>.
        /// <paramref name="prefix"/> includes SQLite's <c>$</c> and is no prefix of another list's on the command:
        /// <c>"$v"</c> at index 10 and <c>"$v1"</c> at index 0 both give <c>$v10</c>.
        /// </summary>
        public string BindInList(string prefix, IReadOnlyCollection<string> values)
        {
            ArgumentNullException.ThrowIfNull(command);
            ArgumentNullException.ThrowIfNull(values);
            ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

            if (!prefix.StartsWith('$'))
            {
                throw new ArgumentException(
                    "Prefix must start with '$'. Without it, SQLite reads the placeholders as column names.",
                    nameof(prefix));
            }

            if (values.Count == 0)
            {
                throw new ArgumentException(
                    "Cannot bind an empty list; skip the query when the list is empty.",
                    nameof(values));
            }

            var placeholders = new string[values.Count];
            var index = 0;
            foreach (var value in values)
            {
                var name = $"{prefix}{index}";
                command.Parameters.AddWithValue(name, value);
                placeholders[index] = name;
                index++;
            }
            return string.Join(", ", placeholders);
        }

        /// <summary>Binds ids in the <c>"D"</c> form every id column in the workspace database uses.</summary>
        public string BindInList(string prefix, IReadOnlyCollection<Guid> ids)
        {
            ArgumentNullException.ThrowIfNull(ids);

            var formatted = new string[ids.Count];
            var index = 0;
            foreach (var id in ids)
            {
                formatted[index++] = id.ToString("D");
            }
            return command.BindInList(prefix, formatted);
        }

        /// <summary>
        /// Runs the command once per row, after <paramref name="bind"/> sets that row's parameter values.
        /// Reusing one command parses the SQL once instead of once per row.
        /// </summary>
        public async Task ExecutePerRowAsync<T>(IEnumerable<T> rows, Action<T> bind, CancellationToken cancellationToken)
        {
            foreach (var row in rows)
            {
                bind(row);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
