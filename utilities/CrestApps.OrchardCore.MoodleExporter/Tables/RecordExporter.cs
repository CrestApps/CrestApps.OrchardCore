using System.Text.Encodings.Web;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.MoodleExporter.Database;
using CrestApps.OrchardCore.MoodleExporter.Running;

namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <summary>
/// Writes the rows of every table into files with one row a line.
/// </summary>
/// <param name="database">The database.</param>
/// <param name="scope">What is left out.</param>
/// <param name="console">Is told how far it is.</param>
internal sealed class RecordExporter(MoodleDatabase database, ExportScope scope, IExporterConsole console)
{
    private static readonly JsonWriterOptions _json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Counts the rows of every table, without reading them.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The tables that are there.</returns>
    public async Task<IReadOnlyDictionary<string, long>> CountAsync(CancellationToken cancellationToken)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var table in Present())
        {
            counts[table.Name] = await database.ReadNumberAsync(new TableQuery(table, database, scope).Count(), cancellationToken);
        }

        return counts;
    }

    /// <summary>
    /// Gets the tables every supported Moodle has and this one lacks.
    /// </summary>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> GetMissingTables()
        => [.. ExportedTables.All.Where(table => !table.IsOptional && !IsPresent(table)).Select(table => table.Name).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Writes the rows.
    /// </summary>
    /// <param name="folder">The folder to write to.</param>
    /// <param name="files">Is given each row of the table of files, and adds to it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was written of each table.</returns>
    public async Task<SortedDictionary<string, SitePackageTable>> ExportAsync(string folder, Action<IDictionary<string, string>> files, CancellationToken cancellationToken)
    {
        var tables = new SortedDictionary<string, SitePackageTable>(StringComparer.Ordinal);
        var names = await ReadModuleNamesAsync(cancellationToken);

        foreach (var table in Present())
        {
            var query = new TableQuery(table, database, scope);
            var counted = await database.ReadNumberAsync(query.Count(), cancellationToken);
            var written = new SitePackageTable { Counted = counted, MissingColumns = [.. query.Missing], UnknownColumns = [.. query.Unknown] };
            tables[table.Name] = written;

            if (table.IsCountedOnly)
            {
                continue;
            }

            console.Write($"  {table.Name}: {counted:N0}");
            written.Rows = await WriteAsync(table, query, Path.Combine(folder, table.Name + ".jsonl"), names, files, cancellationToken);

            if (written.Rows != counted)
            {
                // Both were read in the same transaction, so this is a mistake of the exporter and not of a busy site.
                throw new ExporterException($"The table '{table.Name}' has {counted} rows and {written.Rows} were read.");
            }
        }

        return tables;
    }

    private IEnumerable<ExportedTable> Present()
        => ExportedTables.All.Where(IsPresent);

    private bool IsPresent(ExportedTable table)
        => database.HasTable(table.Source) && (table.Module is null || database.HasTable(table.Module));

    private async Task<long> WriteAsync(ExportedTable table, TableQuery query, string path, Dictionary<long, string> names, Action<IDictionary<string, string>> files, CancellationToken cancellationToken)
    {
        var count = 0L;
        await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1024 * 1024);
        await using var json = new Utf8JsonWriter(file, _json);

        // One activity at a time: the database sorts little, and uses its indexes.
        IReadOnlyList<long?> modules = table.Module is null ? [null] : await ReadModulesAsync(table.Module, cancellationToken);

        foreach (var module in modules)
        {
            await foreach (var reader in database.ReadAsync(query.Read(module), cancellationToken))
            {
                var row = new Dictionary<string, string>(query.Columns.Count + 2, StringComparer.Ordinal) { ["id"] = MoodleDatabase.GetText(reader, 0) };

                for (var index = 0; index < query.Columns.Count; index++)
                {
                    row[query.Columns[index]] = MoodleDatabase.GetText(reader, index + 1);
                }

                if (table.Name == ExportedTables.CourseModules && names.TryGetValue(long.Parse(row["id"], System.Globalization.CultureInfo.InvariantCulture), out var name))
                {
                    row["name"] = name;
                }
                else if (table.Name == ExportedTables.Files)
                {
                    files(row);
                }

                Write(json, row);
                file.WriteByte((byte)'\n');
                count++;
            }
        }

        return count;
    }

    private static void Write(Utf8JsonWriter json, Dictionary<string, string> row)
    {
        json.WriteStartObject();

        foreach (var (name, value) in row)
        {
            // A value that isn't there says the same as one that is null.
            if (value is not null)
            {
                json.WriteString(name, value);
            }
        }

        json.WriteEndObject();
        json.Flush();
        json.Reset();
    }

    private async Task<IReadOnlyList<long?>> ReadModulesAsync(string module, CancellationToken cancellationToken)
    {
        var modules = new List<long?>();

        await foreach (var reader in database.ReadAsync($"SELECT cm.id FROM {{course_modules}} cm JOIN {{modules}} m ON m.id = cm.module WHERE m.name = '{module}' ORDER BY cm.id", cancellationToken))
        {
            modules.Add(reader.GetInt64(0));
        }

        return modules;
    }

    // The name of an activity is in the table of its kind, and there is one for each plug-in.
    private async Task<Dictionary<long, string>> ReadModuleNamesAsync(CancellationToken cancellationToken)
    {
        var kinds = new List<string>();

        await foreach (var reader in database.ReadAsync("SELECT name FROM {modules} ORDER BY id", cancellationToken))
        {
            kinds.Add(reader.GetString(0));
        }

        var names = new Dictionary<long, string>();

        foreach (var kind in kinds.Where(kind => kind.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') && database.GetColumns(kind).Contains("name")))
        {
            await foreach (var reader in database.ReadAsync($"SELECT cm.id, a.name FROM {{course_modules}} cm JOIN {{modules}} m ON m.id = cm.module JOIN {{{kind}}} a ON a.id = cm.instance WHERE m.name = '{kind}'", cancellationToken))
            {
                names[reader.GetInt64(0)] = MoodleDatabase.GetText(reader, 1);
            }
        }

        return names;
    }
}
