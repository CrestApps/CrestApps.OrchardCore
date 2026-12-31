using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Infrastructure.Indexing.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Services;

internal sealed class PostgreSQLAIDataSourceSourceHandler : IAIDataSourceSourceHandler
{
    private const int BatchSize = 1000;

    private readonly IServiceProvider _serviceProvider;
    private readonly PostgreSQLDataSourceOptions _options;
    private readonly ILogger<PostgreSQLAIDataSourceSourceHandler> _logger;
    private readonly PostgreSQLConnectionPools _connectionPools;
    private readonly PostgreSQLConnectionGuard _connectionGuard;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSQLAIDataSourceSourceHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="options">The global PostgreSQL data source options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="connectionPools">The tenant's connection pools, which outlive a read.</param>
    /// <param name="connectionGuard">The rules a connection is held to; <see langword="null"/> refuses the global
    /// connection string and holds a data source's own one to the strictest rules.</param>
    public PostgreSQLAIDataSourceSourceHandler(
        IServiceProvider serviceProvider,
        IOptions<PostgreSQLDataSourceOptions> options,
        ILogger<PostgreSQLAIDataSourceSourceHandler> logger,
        PostgreSQLConnectionPools connectionPools,
        PostgreSQLConnectionGuard connectionGuard = null)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _logger = logger;
        _connectionPools = connectionPools;
        _connectionGuard = connectionGuard ?? new PostgreSQLConnectionGuard(shellSettings: null, options: null);
    }

    public string SourceType => AIDataSourceSourceTypes.PostgreSQL;

    public async ValueTask ValidateAsync(
        AIDataSource dataSource,
        ValidationResultDetails result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(result);

        if (!dataSource.TryGet<PostgreSQLSourceMetadata>(out var metadata))
        {
            result.Fail(new ValidationResult("PostgreSQL source settings are required.", [nameof(PostgreSQLSourceMetadata)]));

            return;
        }

        var hasConnectionString = dataSource.GetStoredSecret(nameof(metadata.ConnectionString), metadata.ConnectionString).IsSet;

        if (!hasConnectionString && string.IsNullOrWhiteSpace(_options.ConnectionString))
        {
            result.Fail(new ValidationResult($"PostgreSQL connection string is required. Provide one for this data source or configure '{PostgreSQLDataSourceOptionsConfiguration.SharedConfigurationSectionName}:{nameof(PostgreSQLDataSourceOptions.ConnectionString)}'.", [nameof(PostgreSQLSourceMetadata.ConnectionString)]));
        }

        if (string.IsNullOrWhiteSpace(metadata.TableName))
        {
            result.Fail(new ValidationResult("PostgreSQL table name is required.", [nameof(PostgreSQLSourceMetadata.TableName)]));
        }
        else if (!hasConnectionString &&
            !string.IsNullOrWhiteSpace(_options.ConnectionString) &&
            !_connectionGuard.IsApprovedTable(metadata.TableName))
        {
            result.Fail(new ValidationResult(PostgreSQLConnectionGuard.NotApprovedError, [nameof(PostgreSQLSourceMetadata.TableName)]));
        }

        // The editor, the recipe step and the API all validate here, and each stores the connection string protected or
        // names the secret that holds it.
        if (hasConnectionString &&
            await ReadConnectionStringAsync(dataSource, metadata) is { } connectionString &&
            await _connectionGuard.GetErrorAsync(connectionString, cancellationToken) is { } error)
        {
            result.Fail(new ValidationResult(error, [nameof(PostgreSQLSourceMetadata.ConnectionString)]));
        }
    }

    public ValueTask<string> GetReferenceTypeAsync(
        AIDataSource dataSource,
        CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SourceType);

    public async IAsyncEnumerable<KeyValuePair<string, SourceDocument>> ReadAsync(
        AIDataSource dataSource,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var metadata = GetMetadata(dataSource);
        using var pool = await RentPoolAsync(dataSource, metadata, cancellationToken);
        var quotedTableName = QuoteCompositeIdentifier(metadata.TableName);
        var sortColumn = ResolveSortColumn(dataSource);
        var offset = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var batchOffset = offset;
            var documents = await ReadDocumentsAsync(
                pool.DataSource,
                dataSource,
                command =>
                {
                    command.CommandText = $"""SELECT * FROM {quotedTableName} ORDER BY {sortColumn} LIMIT @limit OFFSET @offset""";
                    command.Parameters.AddWithValue("limit", BatchSize);
                    command.Parameters.AddWithValue("offset", batchOffset);
                },
                cancellationToken);

            foreach (var document in documents)
            {
                yield return document;
            }

            if (documents.Count < BatchSize)
            {
                yield break;
            }

            offset += BatchSize;
        }
    }

    public async IAsyncEnumerable<KeyValuePair<string, SourceDocument>> ReadByIdsAsync(
        AIDataSource dataSource,
        IEnumerable<string> documentIds,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var ids = documentIds?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];

        if (ids.Length == 0)
        {
            yield break;
        }

        var metadata = GetMetadata(dataSource);
        using var pool = await RentPoolAsync(dataSource, metadata, cancellationToken);
        var quotedTableName = QuoteCompositeIdentifier(metadata.TableName);
        var keyColumn = ResolveKeyColumn(dataSource);

        var documents = await ReadDocumentsAsync(
            pool.DataSource,
            dataSource,
            command =>
            {
                var parameterNames = new List<string>();

                for (var i = 0; i < ids.Length; i++)
                {
                    var parameterName = $"@id{i}";
                    parameterNames.Add(parameterName);
                    command.Parameters.AddWithValue(parameterName, ids[i]);
                }

                command.CommandText = $"""SELECT * FROM {quotedTableName} WHERE {keyColumn} IN ({string.Join(", ", parameterNames)})""";
            },
            cancellationToken);

        foreach (var document in documents)
        {
            yield return document;
        }
    }

    // Reads the whole answer before it hands a document on. The caller embeds a document or asks a model about it, and the
    // connection would wait for that, while other reads wait for the connection.
    private static async Task<List<KeyValuePair<string, SourceDocument>>> ReadDocumentsAsync(
        NpgsqlDataSource pool,
        AIDataSource dataSource,
        Action<NpgsqlCommand> prepare,
        CancellationToken cancellationToken)
    {
        for (var isFirstTry = true; ; isFirstTry = false)
        {
            await using var connection = await pool.OpenConnectionAsync(cancellationToken);

            try
            {
                return await ReadDocumentsAsync(connection, dataSource, prepare, cancellationToken);
            }
            catch (NpgsqlException) when (isFirstTry && connection.State != ConnectionState.Open)
            {
                // The connection is gone, not only the command: most likely the server restarted, or the network dropped it,
                // while it waited in the pool. The others in the pool are no better, so the second try signs in again.
                pool.Clear();
            }
        }
    }

    private static async Task<List<KeyValuePair<string, SourceDocument>>> ReadDocumentsAsync(
        NpgsqlConnection connection,
        AIDataSource dataSource,
        Action<NpgsqlCommand> prepare,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        prepare(command);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var documents = new List<KeyValuePair<string, SourceDocument>>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var row = ReadRow(reader);
            var key = ResolveKey(row, dataSource.KeyFieldName);

            documents.Add(new KeyValuePair<string, SourceDocument>(
                key,
                ExtractDocument(row, dataSource.TitleFieldName, dataSource.ContentFieldName)));
        }

        return documents;
    }

    private static PostgreSQLSourceMetadata GetMetadata(AIDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        if (!dataSource.TryGet<PostgreSQLSourceMetadata>(out var metadata))
        {
            throw new InvalidOperationException("PostgreSQL source metadata is missing.");
        }

        return metadata;
    }

    // The pool a read connects through: the host's global connection string as it is, for an approved table, or the data
    // source's own one held to the connection rules and pinned to the checked address (review 3). The rules run for every
    // read, and only then is a pool an earlier read made used again.
    private async Task<PostgreSQLConnectionPools.Rental> RentPoolAsync(
        AIDataSource dataSource,
        PostgreSQLSourceMetadata metadata,
        CancellationToken cancellationToken)
    {
        // Data sources without their own connection string use the globally configured one.
        var stored = dataSource.GetStoredSecret(nameof(metadata.ConnectionString), metadata.ConnectionString);

        if (!stored.IsSet)
        {
            if (string.IsNullOrWhiteSpace(_options.ConnectionString))
            {
                throw new InvalidOperationException($"No PostgreSQL connection string is available for data source '{dataSource.ItemId}'. Provide one for this data source or configure '{PostgreSQLDataSourceOptionsConfiguration.SharedConfigurationSectionName}:{nameof(PostgreSQLDataSourceOptions.ConnectionString)}'.");
            }

            // Checked before every sync too: the host's approval may have changed since the save.
            if (!_connectionGuard.IsApprovedTable(metadata.TableName))
            {
                throw new InvalidOperationException(PostgreSQLConnectionGuard.NotApprovedError);
            }

            return _connectionPools.Rent(PostgreSQLConnectionPools.GetKey(_options.ConnectionString), () => NpgsqlDataSource.Create(PostgreSQLConnectionPools.CloseIdleConnectionsSooner(new NpgsqlConnectionStringBuilder(_options.ConnectionString))));
        }

        var server = await _connectionGuard.CheckAsync(await ReadConnectionStringAsync(dataSource, metadata), cancellationToken);

        return _connectionPools.Rent(PostgreSQLConnectionPools.GetKey(server.ConnectionString, server), () => _connectionGuard.CreateDataSource(server));
    }

    // The data source's own connection string, protected on the record or held by the secret it names.
    private Task<string> ReadConnectionStringAsync(AIDataSource dataSource, PostgreSQLSourceMetadata metadata)
        => dataSource.ReadCredentialAsync(_serviceProvider, nameof(metadata.ConnectionString), metadata.ConnectionString, _logger);

    private static Dictionary<string, object> ReadRow(NpgsqlDataReader reader)
    {
        var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < reader.FieldCount; i++)
        {
            row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        }

        return row;
    }

    private static string ResolveKeyColumn(AIDataSource dataSource)
    {
        return string.IsNullOrWhiteSpace(dataSource.KeyFieldName)
            ? QuoteCompositeIdentifier("id")
            : QuoteCompositeIdentifier(dataSource.KeyFieldName);
    }

    private static string ResolveSortColumn(AIDataSource dataSource) => ResolveKeyColumn(dataSource);

    private static string ResolveKey(Dictionary<string, object> row, string keyFieldName)
    {
        if (!string.IsNullOrWhiteSpace(keyFieldName) &&
            row.TryGetValue(keyFieldName, out var configuredValue) &&
            configuredValue != null)
        {
            return configuredValue.ToString();
        }

        if (row.TryGetValue("id", out var idValue) && idValue != null)
        {
            return idValue.ToString();
        }

        return null;
    }

    private static SourceDocument ExtractDocument(
        Dictionary<string, object> row,
        string titleFieldName,
        string contentFieldName)
    {
        string title = null;
        string content = null;

        if (!string.IsNullOrWhiteSpace(titleFieldName) &&
            row.TryGetValue(titleFieldName, out var titleValue) &&
            titleValue != null)
        {
            title = titleValue.ToString();
        }

        if (!string.IsNullOrWhiteSpace(contentFieldName) &&
            row.TryGetValue(contentFieldName, out var contentValue) &&
            contentValue != null)
        {
            content = contentValue.ToString();
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            var json = new JsonObject();

            foreach (var kvp in row)
            {
                json[kvp.Key] = JsonValue.Create(kvp.Value?.ToString());
            }

            content = json.ToJsonString();
        }

        if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(content))
        {
            title = AIDataSourceExtensions.GetTitleFromContent(content);
        }

        return new SourceDocument
        {
            Title = title,
            Content = content,
            Fields = row.ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase),
        };
    }

    private static string QuoteCompositeIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);

        return string.Join(
            ".",
            identifier
                .Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(segment => "\"" + segment.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
    }
}
