using System.Net;
using Npgsql;

namespace CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Services;

/// <summary>
/// The server a connection string a tenant entered names, once <see cref="PostgreSQLConnectionGuard"/> held it to its rules.
/// </summary>
/// <param name="ConnectionString">The connection string, as it was entered.</param>
/// <param name="Builder">The parsed connection string, held to the rules.</param>
/// <param name="Host">The server's name, as the connection string gives it.</param>
/// <param name="Address">The address that was checked, which is the one connected to.</param>
internal sealed record PostgreSQLServer(string ConnectionString, NpgsqlConnectionStringBuilder Builder, string Host, IPAddress Address);
