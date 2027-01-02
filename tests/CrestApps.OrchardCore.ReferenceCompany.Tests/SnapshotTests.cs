using System.Diagnostics;
using System.Net;
using System.Text.Json;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundJobs;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// The whole company put back to where it started, as it is between two runs of a task.
/// </summary>
public sealed class SnapshotTests : IClassFixture<CompanySnapshotSite>
{
    private const string Tenant = ReferenceCompanySite.Tenant;
    private const int Rounds = 50;

    private readonly CompanySnapshotSite _site;
    private readonly OrchardTestHost _host;
    private readonly TenantSnapshot _snapshot;

    public SnapshotTests(CompanySnapshotSite site)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A snapshot of a tenant needs SQLite.");

        _site = site;
        _host = site.Host;
        _snapshot = site.Snapshot;
    }

    [Fact]
    public async Task Company_IsTheSameAfterEveryRestore()
    {
        var state = (await ReferenceCompany.ReadStateAsync(_host, Tenant)).ComputeHash();
        var tables = await CompanyDisturbance.ReadTableHashesAsync(_host, Tenant);
        var moment = _host.Clock.UtcNow;
        var times = new List<double>();

        for (var round = 1; round <= Rounds; round++)
        {
            await CompanyDisturbance.ApplyAsync(_host, Tenant);

            if (round == 1)
            {
                // What is put back has to be gone first.
                Assert.NotEmpty(_host.Outbound.Emails);
                Assert.True(await HasMediaFileAsync());
                Assert.True((await CompanyDisturbance.ReadTableHashesAsync(_host, Tenant)).Count(table => tables.GetValueOrDefault(table.Key) != table.Value) > 50);
            }

            var started = Stopwatch.GetTimestamp();
            await _host.RestoreTenantAsync(_snapshot);

            // A reset is done when the site answers again.
            await _host.InTenantAsync(Tenant, services => services.GetRequiredService<ISiteService>().GetSiteSettingsAsync());
            times.Add(Stopwatch.GetElapsedTime(started).TotalSeconds);

            Assert.Equal(state, (await ReferenceCompany.ReadStateAsync(_host, Tenant)).ComputeHash());
            Assert.Equal(moment, _host.Clock.UtcNow);
            Assert.Empty(_host.Outbound.Emails);
            Assert.False(await HasMediaFileAsync());
        }

        Assert.Equal(tables, await CompanyDisturbance.ReadTableHashesAsync(_host, Tenant));

        times.Sort();
        await WriteTimesAsync(times);
    }

    [Fact]
    public async Task JobQueuedBeforeARestore_DoesNotRunAfterIt()
    {
        var mayGoOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);

        await _host.InTenantAsync(Tenant, services => HttpBackgroundJob.ExecuteAfterEndOfRequestAsync("left-behind", async scope =>
        {
            await mayGoOn.Task.WaitAsync(TestContext.Current.CancellationToken);

            var siteService = scope.ServiceProvider.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.SiteName = "Left behind";
            await siteService.UpdateSiteSettingsAsync(site);
            finished.SetResult(Stopwatch.GetTimestamp());
        }));

        var restore = _host.RestoreTenantAsync(_snapshot);
        Assert.False(restore.IsCompleted);

        mayGoOn.SetResult();
        await restore;
        var restored = Stopwatch.GetTimestamp();

        // The job is either over or never runs.
        Assert.True(finished.Task.IsCompletedSuccessfully);
        Assert.True(await finished.Task < restored);
        Assert.NotEqual("Left behind", await _host.InTenantAsync(Tenant, async services => (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).SiteName));
    }

    [Fact]
    public async Task RequestsDuringARestore_WaitForTheRestoredSite()
    {
        using var done = new CancellationTokenSource();
        var requests = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            using var client = await _host.CreateClientAsync(cancellationToken: TestContext.Current.CancellationToken);
            var count = 0;

            while (!done.IsCancellationRequested)
            {
                // The admin sends a visitor to the login page. The login page itself limits how often it is asked for.
                using var response = await client.GetAsync("Admin", TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                count++;
            }

            return count;
        })).ToList();

        try
        {
            for (var round = 0; round < 3; round++)
            {
                await _host.RestoreTenantAsync(_snapshot);
            }
        }
        finally
        {
            await done.CancelAsync();
        }

        Assert.All(await Task.WhenAll(requests), count => Assert.True(count > 0));
    }

    [Fact]
    public async Task NewHostWithTheSnapshot_HasTheSameCompany()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"crestapps-snapshot-{Guid.NewGuid():N}");

        try
        {
            var state = (await ReferenceCompany.ReadStateAsync(_host, Tenant)).ComputeHash();
            await _host.SnapshotTenantAsync(Tenant, folder);

            await using var host = await ReferenceCompanySite.StartAsync(TenantSnapshot.Load(folder));

            Assert.Equal(state, (await ReferenceCompany.ReadStateAsync(host, Tenant)).ComputeHash());
            Assert.Equal(_host.Clock.UtcNow, host.Clock.UtcNow);

            // The administrator's password and the keys came along.
            using var client = await host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
            using var response = await client.GetAsync("Admin", TestContext.Current.CancellationToken);

            Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Load_RefusesASnapshotThatWasCutShort()
        => Assert.Throws<InvalidOperationException>(() => TenantSnapshot.Load(Path.GetTempPath()));

    private Task<bool> HasMediaFileAsync()
        => _host.InTenantAsync(Tenant, async services => await services.GetRequiredService<IMediaFileStore>().GetFileInfoAsync(CompanyDisturbance.MediaFile) is not null);

    private async Task WriteTimesAsync(List<double> times)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestResults", "reference-company-reset.json");
        var result = JsonSerializer.Serialize(new
        {
            setUpSeconds = Math.Round(_site.SetUpTime.TotalSeconds, 2),
            snapshotSeconds = Math.Round(_site.SnapshotTime.TotalSeconds, 2),
            resets = times.Count,
            medianResetSeconds = Math.Round(times[times.Count / 2], 2),
            slowestResetSeconds = Math.Round(times[^1], 2),
        });

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        await File.WriteAllTextAsync(path, result, TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper.WriteLine(result);
    }
}
