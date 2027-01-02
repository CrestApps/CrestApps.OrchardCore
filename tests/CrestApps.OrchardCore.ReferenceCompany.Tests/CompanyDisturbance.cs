using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data;
using OrchardCore.Email;
using OrchardCore.Environment.Shell;
using OrchardCore.Media;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// Changes something in every module of a site, so that putting it back has something to do everywhere.
/// </summary>
internal static class CompanyDisturbance
{
    /// <summary>
    /// The media file that is left behind.
    /// </summary>
    public const string MediaFile = "left-behind.txt";

    /// <summary>
    /// Changes one content item of every type, deletes the last row of every table, adds a file, sends an email, turns a
    /// feature off and moves the clock.
    /// </summary>
    public static async Task ApplyAsync(OrchardTestHost host, string tenantName)
    {
        await host.InTenantAsync(tenantName, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var contentManager = services.GetRequiredService<IContentManager>();
            var types = (await session.QueryIndex<ContentItemIndex>(index => index.Latest).ListAsync(TestContext.Current.CancellationToken)).GroupBy(index => index.ContentType, StringComparer.Ordinal).Select(group => group.First().ContentItemId).ToList();

            foreach (var contentItem in await contentManager.GetAsync(types, VersionOptions.Latest))
            {
                contentItem.DisplayText = "Changed";
                await session.SaveAsync(contentItem, cancellationToken: TestContext.Current.CancellationToken);
            }

            await services.GetRequiredService<IMediaFileStore>().CreateFileFromStreamAsync(MediaFile, new MemoryStream(Encoding.UTF8.GetBytes("left behind")), overwrite: true);
            await services.GetRequiredService<IEmailService>().SendAsync(new MailMessage { To = "someone@example.com", Subject = "Left behind", TextBody = "Left behind" });
        });

        await host.InTenantAsync(tenantName, services => ExecuteAsync(services, async connection =>
        {
            await RunAsync(connection, "PRAGMA foreign_keys = OFF");

            foreach (var table in await ReadTablesAsync(connection))
            {
                // The site has to start again to be put back, so what it starts from stays.
                if (table is not ("Document" or "Identifiers"))
                {
                    await RunAsync(connection, $"DELETE FROM \"{table}\" WHERE rowid = (SELECT MAX(rowid) FROM \"{table}\")");
                }
            }
        }));

        await host.InTenantAsync(tenantName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();

            await features.DisableFeaturesAsync((await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == "OrchardCore.Markdown" || feature.Id == "CrestApps.OrchardCore.Reports"), force: true);
        });

        host.Clock.Advance(TimeSpan.FromDays(3));
    }

    /// <summary>
    /// Returns the hash of every row of every table, which shows more than the business state does.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>> ReadTableHashesAsync(OrchardTestHost host, string tenantName)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);

        await host.InTenantAsync(tenantName, services => ExecuteAsync(services, async connection =>
        {
            foreach (var table in await ReadTablesAsync(connection))
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT rowid, * FROM \"{table}\" ORDER BY rowid";

                await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

                while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                {
                    var values = new object[reader.FieldCount];
                    reader.GetValues(values);
                    hash.AppendData(Encoding.UTF8.GetBytes(string.Join('|', values) + '\n'));
                }

                hashes[table] = Convert.ToHexString(hash.GetHashAndReset());
            }
        }));

        return hashes;
    }

    private static async Task ExecuteAsync(IServiceProvider services, Func<DbConnection, Task> operation)
    {
        await using var connection = services.GetRequiredService<IDbConnectionAccessor>().CreateConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await operation(connection);
    }

    private static async Task<List<string>> ReadTablesAsync(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var tables = new List<string>();

        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    private static async Task RunAsync(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
