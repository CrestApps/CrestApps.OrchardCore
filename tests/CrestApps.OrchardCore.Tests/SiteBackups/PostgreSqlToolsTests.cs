using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Core.Providers;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A PostgreSQL server is dumped by tools that are at least as new as it is, and no newer than needed.
/// </summary>
public sealed class PostgreSqlToolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("crestapps-pg-tools-").FullName;

    [Theory]
    [InlineData(90, 91)]
    [InlineData(91, 91)]
    [InlineData(92, 93)]
    [InlineData(94, null)]
    public async Task TheOldestVersionThatIsNewEnough_IsChosen(int server, int? expected)
    {
        // Arrange: versions that don't exist, as the computer that runs the test can have tools of its own.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-ins for the tools are shell scripts.");
        var tools = new PostgreSqlTools(Options.Create(new SiteBackupsOptions { PostgreSqlToolsFolders = [CreateTool(93), CreateTool(91)] }));

        // Act & Assert
        if (expected is null)
        {
            var exception = await Assert.ThrowsAsync<SiteBackupException>(() => tools.FindAsync(PostgreSqlTools.Dump, server, TestContext.Current.CancellationToken));
            Assert.Equal(SiteBackupErrors.NoDatabaseTools, exception.Error);
            Assert.True(exception.NeedsPerson);
        }
        else
        {
            Assert.Equal(expected, (await tools.FindAsync(PostgreSqlTools.Dump, server, TestContext.Current.CancellationToken)).Major);
        }
    }

    public void Dispose()
        => Directory.Delete(_root, recursive: true);

    private string CreateTool(int major)
    {
        var folder = Path.Combine(_root, major.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var file = Path.Combine(folder, PostgreSqlTools.Dump);
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, $"#!/bin/sh\necho 'pg_dump (PostgreSQL) {major}.2 (Debian {major}.2-1)'\n");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return folder;
    }
}
