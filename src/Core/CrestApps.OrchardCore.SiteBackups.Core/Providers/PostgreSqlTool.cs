namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// A client tool of PostgreSQL on this server.
/// </summary>
/// <param name="FilePath">The program.</param>
/// <param name="Major">Its major version.</param>
public sealed record PostgreSqlTool(string FilePath, int Major);
