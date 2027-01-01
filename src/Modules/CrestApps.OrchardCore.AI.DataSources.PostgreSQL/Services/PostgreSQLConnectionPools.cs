using System.Security.Cryptography;
using System.Text;
using Npgsql;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Services;

/// <summary>
/// The connection pools of a tenant's PostgreSQL data sources, one for each connection string and checked address. A pool
/// lives in an <see cref="NpgsqlDataSource"/>, so a read that made one and disposed it signed in to the server for every
/// chat turn. A read rents the pool instead, and a pool nobody rented for a while is disposed when the next one is rented.
/// </summary>
/// <remarks>
/// It only keeps pools: whoever rents one checks the connection string and the server's address first, every time. The
/// address is part of the key, so a name that leads to another address gets another pool and never a connection to the
/// earlier one.
/// </remarks>
internal sealed class PostgreSQLConnectionPools : IDisposable
{
    // Longer than an idle connection stays open, unless the connection string says otherwise, so a disposed pool is an
    // empty one.
    internal static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(10);

    // How long an idle connection stays open, in seconds: long enough for the next turn of a chat. Npgsql's own 5 minutes
    // would let each tenant of a host hold connections of a server they share, and outlast what a firewall or a load
    // balancer lets an idle connection live.
    private const int ConnectionIdleSeconds = 60;

    private readonly Dictionary<string, Pool> _pools = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private readonly IClock _clock;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSQLConnectionPools"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    public PostgreSQLConnectionPools(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Gets the key of the pool of a connection string and, when it was checked, of the server it leads to. It carries a
    /// hash, so the passwords of the connection strings are not kept a second time.
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="server">The checked server, or <see langword="null"/> for the connection string of the host.</param>
    /// <returns>The key.</returns>
    public static string GetKey(string connectionString, PostgreSQLServer server = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(connectionString)));

        return server is null ? hash : $"{hash}|{server.Host}|{server.Address}";
    }

    /// <summary>
    /// Lets the pool of a connection string close a connection that was idle for a minute. A connection string that says
    /// how long an idle connection lives, or how often the pool looks, keeps what it says.
    /// </summary>
    /// <param name="builder">The connection string, which is changed.</param>
    /// <returns>The same connection string.</returns>
    public static NpgsqlConnectionStringBuilder CloseIdleConnectionsSooner(NpgsqlConnectionStringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (!builder.ShouldSerialize("Connection Idle Lifetime") && !builder.ShouldSerialize("Connection Pruning Interval"))
        {
            builder.ConnectionIdleLifetime = ConnectionIdleSeconds;
        }

        return builder;
    }

    /// <summary>
    /// Rents the pool of a key, and makes it when there is none.
    /// </summary>
    /// <param name="key">The key, from <see cref="GetKey"/>.</param>
    /// <param name="create">Makes the pool. It opens no connection.</param>
    /// <returns>The rented pool, which the caller disposes when its read is done; the pool stays.</returns>
    public Rental Rent(string key, Func<NpgsqlDataSource> create)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(create);

        List<Pool> idle;
        Pool pool;

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_pools.TryGetValue(key, out pool))
            {
                _pools[key] = pool = new Pool(create());
            }

            pool.Rentals++;
            idle = TakeIdle();
        }

        foreach (var entry in idle)
        {
            entry.DataSource.Dispose();
        }

        return new Rental(this, pool);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        List<Pool> pools;

        lock (_lock)
        {
            _disposed = true;
            pools = [.. _pools.Values];
            _pools.Clear();
        }

        foreach (var pool in pools)
        {
            pool.DataSource.Dispose();
        }
    }

    // Removes the pools nobody rents and nobody rented lately. Called with the lock held.
    private List<Pool> TakeIdle()
    {
        var before = _clock.UtcNow - IdleTime;
        var keys = _pools.Where(entry => entry.Value.Rentals == 0 && entry.Value.ReturnedUtc < before).Select(entry => entry.Key).ToList();
        var idle = new List<Pool>(keys.Count);

        foreach (var key in keys)
        {
            if (_pools.Remove(key, out var pool))
            {
                idle.Add(pool);
            }
        }

        return idle;
    }

    private void Return(Pool pool)
    {
        lock (_lock)
        {
            pool.Rentals--;
            pool.ReturnedUtc = _clock.UtcNow;
        }
    }

    /// <summary>
    /// A pool while a read uses it, which keeps it from being disposed under the read.
    /// </summary>
    public sealed class Rental : IDisposable
    {
        private readonly PostgreSQLConnectionPools _owner;
        private Pool _pool;

        internal Rental(PostgreSQLConnectionPools owner, Pool pool)
        {
            _owner = owner;
            _pool = pool;
            DataSource = pool.DataSource;
        }

        /// <summary>
        /// Gets the pool to open connections from.
        /// </summary>
        public NpgsqlDataSource DataSource { get; }

        /// <summary>
        /// Gives the pool back. The connections it holds stay open for the next read.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _pool, null) is { } pool)
            {
                _owner.Return(pool);
            }
        }
    }

    internal sealed class Pool
    {
        public Pool(NpgsqlDataSource dataSource)
        {
            DataSource = dataSource;
        }

        public NpgsqlDataSource DataSource { get; }

        public int Rentals { get; set; }

        public DateTime ReturnedUtc { get; set; }
    }
}
