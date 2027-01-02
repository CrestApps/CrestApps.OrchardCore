using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.Core.Security;
using Dapper;
using YesSql;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// The numbers of the site's registry copies, one row each. A number is kept as a keyed hash, so that the table gives
/// nobody a list of telephone numbers.
/// </summary>
public sealed class RegistryNumberTable
{
    /// <summary>
    /// The table's name, before the tenant's prefix.
    /// </summary>
    public const string Name = "DncRegistryNumber";

    /// <summary>
    /// The column with the number of the copy a row is part of.
    /// </summary>
    public const string CopyNumberColumn = "CopyNumber";

    /// <summary>
    /// The column with the hash of the telephone number.
    /// </summary>
    public const string NumberHashColumn = "NumberHash";

    /// <summary>
    /// The most rows one statement adds or removes.
    /// </summary>
    public const int BatchSize = 1_000;

    private const string HashPurpose = "DncRegistry.RegistryFiles";
    private const int CommandTimeoutSeconds = 120;

    // A copy is removed in slices of the hash, which every database can do without a limit clause.
    private const int DeleteSlices = 512;

    private readonly IStore _store;
    private readonly IKeyedHasher _hasher;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryNumberTable"/> class.
    /// </summary>
    /// <param name="store">The site's store.</param>
    /// <param name="hasher">The site's keyed hasher.</param>
    public RegistryNumberTable(
        IStore store,
        IKeyedHasher hasher)
    {
        _store = store;
        _hasher = hasher;
    }

    /// <summary>
    /// Gets the hash a number is kept as.
    /// </summary>
    /// <param name="number">The number in E.164 format.</param>
    /// <returns>The hash.</returns>
    public long Hash(string number)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(_hasher.Hash(HashPurpose, number)), digest);

        return BinaryPrimitives.ReadInt64LittleEndian(digest);
    }

    /// <summary>
    /// Says whether a copy holds a number.
    /// </summary>
    /// <param name="copyNumber">The copy's number.</param>
    /// <param name="number">The number in E.164 format.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when the number is in the copy.</returns>
    public async Task<bool> ContainsAsync(long copyNumber, string number, CancellationToken cancellationToken)
    {
        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            $"SELECT COUNT(*) FROM {Table} WHERE {Column(CopyNumberColumn)} = @Copy AND {Column(NumberHashColumn)} = @Hash",
            new { Copy = copyNumber, Hash = Hash(number) },
            commandTimeout: CommandTimeoutSeconds,
            cancellationToken: cancellationToken)) > 0;
    }

    /// <summary>
    /// Adds and removes numbers in one transaction. Doing it twice gives the same copy.
    /// </summary>
    /// <param name="copyNumber">The copy's number.</param>
    /// <param name="changes">The hashes, and whether each is added. At most <see cref="BatchSize"/>.</param>
    /// <param name="isNewCopy">Whether the rows go into a copy that is still being built, where nothing has to be removed first.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task for the operation.</returns>
    public async Task ApplyAsync(
        long copyNumber,
        IReadOnlyDictionary<long, bool> changes,
        bool isNewCopy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);

        if (changes.Count == 0)
        {
            return;
        }

        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(_store.Configuration.IsolationLevel, cancellationToken);

        // The values are whole numbers made here, so they stand in the statement: no database takes this many parameters.
        if (!isNewCopy)
        {
            await ExecuteAsync(
                $"DELETE FROM {Table} WHERE {Column(CopyNumberColumn)} = {Text(copyNumber)} AND {Column(NumberHashColumn)} IN ({string.Join(',', changes.Keys.Select(Text))})");
        }

        var rows = string.Join(',', changes.Where(change => change.Value).Select(change => $"({Text(copyNumber)},{Text(change.Key)})"));

        if (rows.Length > 0)
        {
            await ExecuteAsync($"INSERT INTO {Table} ({Column(CopyNumberColumn)},{Column(NumberHashColumn)}) VALUES {rows}");
        }

        await transaction.CommitAsync(cancellationToken);

        Task ExecuteAsync(string statement)
            => connection.ExecuteAsync(new CommandDefinition(statement, transaction: transaction, commandTimeout: CommandTimeoutSeconds, cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Gets the parts a copy is removed in, so that no statement holds the database for long.
    /// </summary>
    /// <returns>The lowest and highest hash of each part.</returns>
    public static IEnumerable<(long From, long To)> GetSlices()
    {
        var size = (ulong.MaxValue / DeleteSlices) + 1;

        for (ulong index = 0; index < DeleteSlices; index++)
        {
            yield return (ToHash(index * size), ToHash((index * size) + (size - 1)));
        }

        static long ToHash(ulong offset)
            => unchecked((long)(offset ^ 0x8000000000000000));
    }

    /// <summary>
    /// Removes one part of a copy.
    /// </summary>
    /// <param name="copyNumber">The copy's number.</param>
    /// <param name="slice">The part.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of rows removed.</returns>
    public async Task<int> DeleteSliceAsync(long copyNumber, (long From, long To) slice, CancellationToken cancellationToken)
    {
        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);

        return await connection.ExecuteAsync(new CommandDefinition(
            $"DELETE FROM {Table} WHERE {Column(CopyNumberColumn)} = @Copy AND {Column(NumberHashColumn)} >= @From AND {Column(NumberHashColumn)} <= @To",
            new { Copy = copyNumber, slice.From, slice.To },
            commandTimeout: CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
    }

    private string Table
        => _store.Configuration.SqlDialect.QuoteForTableName(_store.Configuration.TablePrefix + Name, _store.Configuration.Schema);

    private string Column(string name)
        => _store.Configuration.SqlDialect.QuoteForColumnName(name);

    private static string Text(long value)
        => value.ToString(CultureInfo.InvariantCulture);
}
