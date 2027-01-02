using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using OrchardCore.AuditTrail.Models;
using YesSql;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The YesSql session of an MCP request. It hands everything to the session it wraps, and notes when changes are committed,
/// which a session does not tell (<see cref="McpRequestChanges"/>).
/// </summary>
internal sealed class McpRequestSession : ISession
{
    private readonly ISession _inner;
    private readonly McpRequestChanges _changes;
    private readonly McpHeldAuditRecords _auditRecords;
    private readonly List<AuditTrailEvent> _uncommittedEvents = [];
    private long _writesDone;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpRequestSession"/> class.
    /// </summary>
    /// <param name="inner">The session.</param>
    /// <param name="changes">What to note a commit on.</param>
    /// <param name="auditRecords">Holds the Audit Trail events about what was committed.</param>
    public McpRequestSession(
        ISession inner,
        McpRequestChanges changes,
        McpHeldAuditRecords auditRecords)
    {
        _inner = inner;
        _changes = changes;
        _auditRecords = auditRecords;
    }

    /// <inheritdoc/>
    public YesSqlStatistics Statistics => _inner.Statistics;

    /// <inheritdoc/>
    public DbTransaction CurrentTransaction => _inner.CurrentTransaction;

    /// <inheritdoc/>
    public IStore Store => _inner.Store;

    private long Writes => _inner.Statistics.DocumentsInserted + _inner.Statistics.DocumentsUpdated + _inner.Statistics.DocumentsDeleted;

    // Whoever uses the session cancels it, and it cancels itself when it fails to write, also for a query.
    private bool IsCanceled => _inner is Session session && GetCancel(session);

    /// <inheritdoc/>
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _inner.SaveChangesAsync(cancellationToken);

            // A canceled session rolls back here, without telling. An open transaction is no sign of a change: the session opens
            // one to look for changes, and others ask for one to read.
            if (Writes > _writesDone && !IsCanceled)
            {
                _changes.NoteCommit();
                _uncommittedEvents.ForEach(_auditRecords.Remove);
            }
        }
        finally
        {
            _uncommittedEvents.Clear();
            _writesDone = Writes;
        }
    }

    /// <inheritdoc/>
    public Task SaveAsync(object obj, bool checkConcurrency = false, string collection = null, CancellationToken cancellationToken = default)
    {
        if (obj is AuditTrailEvent auditTrailEvent && _changes.AreAllCommitted)
        {
            // It is about what was just committed, so it is stored whatever becomes of the request: by the next commit, or else
            // with the records of the call.
            _auditRecords.Add(auditTrailEvent);
            _uncommittedEvents.Add(auditTrailEvent);
        }
        else
        {
            _changes.NoteChange();
        }

        return _inner.SaveAsync(obj, checkConcurrency, collection, cancellationToken);
    }

    /// <inheritdoc/>
    public void Delete(object item, string collection = null)
    {
        _changes.NoteChange();
        _inner.Delete(item, collection);
    }

    /// <inheritdoc/>
    public bool Import(object item, long id, long version, string collection = null)
    {
        _changes.NoteChange();

        return _inner.Import(item, id, version, collection);
    }

    /// <inheritdoc/>
    public void Detach(object item, string collection = null)
        => _inner.Detach(item, collection);

    /// <inheritdoc/>
    public void Detach(IEnumerable<object> entries, string collection = null)
        => _inner.Detach(entries, collection);

    /// <inheritdoc/>
    public void DetachAll(string collection = null)
        => _inner.DetachAll(collection);

    /// <inheritdoc/>
    public Task<IEnumerable<T>> GetAsync<T>(long[] ids, string collection = null, CancellationToken cancellationToken = default)
        where T : class
        => _inner.GetAsync<T>(ids, collection, cancellationToken);

    /// <inheritdoc/>
    public IQuery Query(string collection = null)
        => _inner.Query(collection);

    /// <inheritdoc/>
    public IQuery<T> ExecuteQuery<T>(ICompiledQuery<T> compiledQuery, string collection = null)
        where T : class
        => _inner.ExecuteQuery(compiledQuery, collection);

    /// <inheritdoc/>
    public Task CancelAsync()
        => _inner.CancelAsync();

    /// <inheritdoc/>
    public Task ResetAsync()
    {
        // What was written and not committed is rolled back.
        _uncommittedEvents.Clear();
        _writesDone = Writes;

        return _inner.ResetAsync();
    }

    /// <inheritdoc/>
    public Task FlushAsync(CancellationToken cancellationToken = default)
        => _inner.FlushAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default)
        => _inner.CreateConnectionAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<DbTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
        => _inner.BeginTransactionAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<DbTransaction> BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default)
        => _inner.BeginTransactionAsync(isolationLevel, cancellationToken);

    /// <inheritdoc/>
    public ISession RegisterIndexes(IIndexProvider[] indexProviders, string collection = null)
    {
        _inner.RegisterIndexes(indexProviders, collection);

        return this;
    }

    /// <inheritdoc/>
    public void Dispose()
        => _inner.Dispose();

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => _inner.DisposeAsync();

    // A field for classes that derive from the session. Without it the MCP site tests fail, on every tool that commits.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_cancel")]
    private static extern ref bool GetCancel(Session session);
}
