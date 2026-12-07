using Microsoft.Data.Sqlite;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Every row of the tables of a database file as text, so a test can show that nothing in them changed.</summary>
internal static class DatabaseDump
{
    /// <param name="tablesToSkip">Tables left out, for example the table of migrations.</param>
    public static async Task<string> TakeAsync(string databasePath, params string[] tablesToSkip)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly");
        await connection.OpenAsync();

        var tables = new List<string>();
        await using (var list = connection.CreateCommand())
        {
            list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var dump = new System.Text.StringBuilder();
        foreach (var table in tables.Where(name => !tablesToSkip.Contains(name)))
        {
            dump.AppendLine($"[{table}]");
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY 1";
            await using var rows = await command.ExecuteReaderAsync();
            while (await rows.ReadAsync())
            {
                var values = new object[rows.FieldCount];
                rows.GetValues(values);
                dump.AppendLine(string.Join("|", values.Select(value => value is DBNull ? "-" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture))));
            }
        }

        return dump.ToString();
    }
}
