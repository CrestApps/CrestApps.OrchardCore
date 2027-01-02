using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The source tables of a pack of the reference company. The seeder writes them into a site, and the calculators work the
/// answers out from them, so neither depends on the other.
/// </summary>
public sealed class ReferenceTables
{
    /// <summary>
    /// The name of the file with the hash of every other file of a pack.
    /// </summary>
    public const string ManifestFileName = "manifest.json";

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly ConcurrentDictionary<string, IReadOnlyList<ReferenceRow>> _tables = new(StringComparer.Ordinal);
    private readonly string _folder;

    private ReferenceTables(string folder)
    {
        _folder = folder;
    }

    /// <summary>
    /// Gets the folder the packs in the repository are copied to.
    /// </summary>
    public static string PacksFolder => Path.Combine(AppContext.BaseDirectory, "reference-company");

    /// <summary>
    /// Opens a pack.
    /// </summary>
    /// <param name="pack">The name of a pack in the repository, or the full path of a pack's folder kept elsewhere.</param>
    /// <returns>The tables.</returns>
    public static ReferenceTables Load(string pack = ReferenceCompanyOptions.DefaultPack)
    {
        ArgumentException.ThrowIfNullOrEmpty(pack);

        var folder = Path.IsPathRooted(pack) ? pack : Path.Combine(PacksFolder, pack);

        return Directory.Exists(folder)
            ? new ReferenceTables(folder)
            : throw new DirectoryNotFoundException($"The reference company has no pack '{pack}'.");
    }

    /// <summary>
    /// Gets the rows of a table, such as <c>accounts</c>.
    /// </summary>
    /// <param name="table">The table's name, without its extension.</param>
    public IReadOnlyList<ReferenceRow> this[string table]
        => _tables.GetOrAdd(table, name => CsvTable.Parse(name, File.ReadAllText(Path.Combine(_folder, name + ".csv"))));

    /// <summary>
    /// Gets the names of the tables of the pack.
    /// </summary>
    public IReadOnlyList<string> Names
        => [.. Directory.EnumerateFiles(_folder, "*.csv").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Finds a row by its key.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The key.</param>
    /// <returns>The row.</returns>
    public ReferenceRow Find(string table, string key)
        => this[table].FirstOrDefault(row => row.Key == key) ?? throw new InvalidOperationException($"The table '{table}' has no row '{key}'.");

    /// <summary>
    /// Reads a file of the pack that is not a table, such as <c>roles</c>.
    /// </summary>
    /// <param name="name">The file's name, without its extension.</param>
    /// <returns>Its JSON.</returns>
    public JsonNode ReadJson(string name)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(_folder, name + ".json")));

    /// <summary>
    /// Reads a file of the pack that is not a table, such as <c>money</c>.
    /// </summary>
    /// <typeparam name="T">What it holds.</typeparam>
    /// <param name="name">The file's name, without its extension.</param>
    /// <returns>What it holds.</returns>
    public T ReadJson<T>(string name)
        => ReadJson(name).Deserialize<T>(_options);

    /// <summary>
    /// Works out the SHA-256 of every file of the pack, except the manifest itself. Line endings are read as LF, so that a
    /// checkout on Windows gives the same values.
    /// </summary>
    /// <returns>The hashes by file name.</returns>
    public IReadOnlyDictionary<string, string> ComputeHashes()
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(_folder))
        {
            var name = Path.GetFileName(path);

            if (name == ManifestFileName)
            {
                continue;
            }

            var text = File.ReadAllText(path).ReplaceLineEndings("\n");

            hashes[name] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }

        return hashes;
    }

    /// <summary>
    /// Returns the same tables with one cell changed, for a test that proves a comparison can fail.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="key">The key of the row.</param>
    /// <param name="column">The column.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The changed tables.</returns>
    public ReferenceTables With(string table, string key, string column, string value)
    {
        var changed = new ReferenceTables(_folder);

        foreach (var (name, rows) in _tables)
        {
            changed._tables[name] = rows;
        }

        if (!Find(table, key).Values.ContainsKey(column))
        {
            throw new InvalidOperationException($"The table '{table}' has no column '{column}'.");
        }

        changed._tables[table] = [.. this[table].Select(row => row.Key != key
            ? row
            : new ReferenceRow(table, new Dictionary<string, string>(row.Values, StringComparer.Ordinal) { [column] = value }))];

        return changed;
    }
}
