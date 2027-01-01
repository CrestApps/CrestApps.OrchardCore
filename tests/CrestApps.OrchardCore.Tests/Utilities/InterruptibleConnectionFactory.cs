using System.Data.Common;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Utilities;

/// <summary>
/// Opens connections with another factory until the database is said to be down, as when a server restarts under a
/// running site.
/// </summary>
internal sealed class InterruptibleConnectionFactory : IConnectionFactory
{
    private readonly IConnectionFactory _factory;

    /// <summary>
    /// Initializes a new instance of the <see cref="InterruptibleConnectionFactory"/> class.
    /// </summary>
    /// <param name="factory">The factory that opens the connections.</param>
    public InterruptibleConnectionFactory(IConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <summary>
    /// Gets or sets whether the database can't be reached.
    /// </summary>
    public bool Down { get; set; }

    /// <inheritdoc/>
    public Type DbConnectionType => _factory.DbConnectionType;

    /// <inheritdoc/>
    public DbConnection CreateConnection()
        => Down ? throw new InvalidOperationException("The database can't be reached.") : _factory.CreateConnection();
}
