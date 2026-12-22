using System.Net;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.AchOrigination;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// What the register of bank files promises on a real database: one taker per file whoever asks at once, reads that see
/// what another unit of work saved, counts of only what was sent, and no way to a rejected file.
/// </summary>
[Collection(BankingSiteCollection.Name)]
public sealed class AchFileStoreTests
{
    private readonly BankingSiteFixture _site;

    public AchFileStoreTests(BankingSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AFile_IsTakenByOneOfManyAtOnce_AndCountsAsSentOnlyOnceItIs()
    {
        // Arrange
        var seeded = await _site.InTenantAsync(services => BankingSeed.BatchAsync(services, "claim", 10m, 20m));
        var file = await FileOfAsync(seeded.BatchId);

        // Act: each asks in a unit of work of its own, and one read the file before the others changed it.
        var (claims, reloaded) = await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<IAchOriginatedFileStore>();

            Assert.Equal(AchFileStatus.Created, (await store.FindByIdAsync(file.ItemId)).Status);

            var results = await Task.WhenAll(Enumerable.Range(1, 4).Select(number => Task.Run(() => _site.InTenantAsync(async scope =>
                (await scope.GetRequiredService<IAchFileService>().ClaimAsync(file.ItemId, "Pipeline " + number)).Succeeded))));

            return (results, (await store.ReloadAsync(file.ItemId)).Status);
        });
        var waiting = await CountAsync(file.ProfileId);
        await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(file.ItemId, "admin"));
        var sent = await CountAsync(file.ProfileId);

        // Assert
        Assert.Single(claims, claimed => claimed);
        Assert.Equal(AchFileStatus.Transmitting, reloaded);
        Assert.Equal((1, 0), waiting);
        Assert.Equal((0, 2), sent);
    }

    [Fact]
    public async Task ABatchMadeBeforeFilesWereRecorded_IsTakenByOneOfManyAtOnce()
    {
        // Arrange
        var seeded = await _site.InTenantAsync(services => BankingSeed.BatchAsync(services, "claim-batch", 10m));

        // Act
        var claims = await Task.WhenAll(Enumerable.Range(1, 4).Select(number => Task.Run(() => _site.InTenantAsync(services =>
            services.GetRequiredService<IDisbursementService>().ClaimFileAsync(seeded.BatchId, "Pipeline " + number)))));

        // Assert
        Assert.Single(claims, claimed => claimed);
        var batch = await BatchAsync(seeded.BatchId);
        Assert.NotNull(batch.DeliveryStartedUtc);
        Assert.Null(batch.DeliveredUtc);
    }

    [Fact]
    public async Task ABatchWhoseFileWasNotSent_CannotBeMarkedPaid_OnItsPage()
    {
        // Arrange
        var seeded = await _site.InTenantAsync(services => BankingSeed.BatchAsync(services, "unsent", 10m));
        var file = await FileOfAsync(seeded.BatchId);
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var page = await client.GetStringAsync("Admin/banking/disbursement-batches", TestContext.Current.CancellationToken);

        // Act
        await PostAsync(client, $"Admin/banking/disbursement-batches/settle/{seeded.BatchId}", page);
        var before = (await BatchAsync(seeded.BatchId)).Status;
        await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(file.ItemId, "admin"));
        await PostAsync(client, $"Admin/banking/disbursement-batches/settle/{seeded.BatchId}", page);

        // Assert
        Assert.Equal(DisbursementBatchStatus.Released, before);
        Assert.Equal(DisbursementBatchStatus.Settled, (await BatchAsync(seeded.BatchId)).Status);
    }

    [Fact]
    public async Task ARejectedFile_CannotBeDownloaded_FromItsPageOrTheBatch()
    {
        // Arrange
        var seeded = await _site.InTenantAsync(services => BankingSeed.BatchAsync(services, "rejected", 10m));
        var file = await FileOfAsync(seeded.BatchId);
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var fromFile = $"Admin/banking/ach-files/download/{file.ItemId}";
        var fromBatch = $"Admin/banking/disbursement-batches/download/{seeded.BatchId}";

        // Act: the batch leads to the recorded file while it waits.
        var waiting = await LocationAsync(client, fromBatch);
        using (var download = await client.GetAsync(fromFile, TestContext.Current.CancellationToken))
        {
            Assert.Equal("text/plain", download.Content.Headers.ContentType.MediaType);
        }

        var rejected = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().RejectAsync(file.ItemId, "Never sent"));

        // Assert
        Assert.True(rejected.Succeeded, rejected.Message);
        Assert.Contains($"/ach-files/download/{file.ItemId}", waiting, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"/ach-files/details/{file.ItemId}", await LocationAsync(client, fromFile), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/disbursement-batches", await LocationAsync(client, fromBatch), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/ach-files/download/", await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AFileTheBankReturnedAPaymentOf_CannotBeRejected()
    {
        // Arrange
        var seeded = await _site.InTenantAsync(services => BankingSeed.BatchAsync(services, "answered", 10m, 20m));
        var file = await FileOfAsync(seeded.BatchId);
        await _site.InTenantAsync(async services =>
        {
            var entries = await services.GetRequiredService<IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId);

            await services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(file.ItemId, "admin");
            Assert.False(await services.GetRequiredService<IAchReturnItemStore>().HasForFileAsync(file.ItemId));

            // A return the banks argue about changes no payment, and proves all the same that the file was processed.
            await services.GetRequiredService<IAchReturnService>().ImportAsync(new AchReturnImportRequest { Content = AchReturnFiles.Build(AchReturnFiles.Return(entries[0], "R61")) });
        });

        // Act
        var (hasItem, result) = await _site.InTenantAsync(async services => (
            await services.GetRequiredService<IAchReturnItemStore>().HasForFileAsync(file.ItemId),
            await services.GetRequiredService<IAchFileService>().RejectAsync(file.ItemId, "Not processed", notProcessed: true)));

        // Assert
        Assert.True(hasItem);
        Assert.False(result.Succeeded);
        Assert.Equal(AchFileStatus.Transmitted, (await FileOfAsync(seeded.BatchId)).Status);
    }

    // The unsent files of the originator, and the entries counted without them.
    private Task<(int Unsent, int Sent)> CountAsync(string profileId)
        => _site.InTenantAsync(async services =>
        {
            var unsent = await services.GetRequiredService<IAchOriginatedFileStore>().ListUnsentIdsAsync(profileId);
            var sent = await services.GetRequiredService<IAchOriginatedEntryStore>().CountAsync(new AchEntryCountQuery { ProfileId = profileId, ExcludedFileIds = unsent });

            return (unsent.Count, sent);
        });

    private Task<AchOriginatedFile> FileOfAsync(string batchId)
        => _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId));

    private Task<DisbursementBatch> BatchAsync(string batchId)
        => _site.InTenantAsync(services => services.GetRequiredService<IDisbursementBatchStore>().ReloadAsync(batchId));

    private static async Task<string> LocationAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        return response.Headers.Location.ToString();
    }

    private static async Task PostAsync(HttpClient client, string path, string page)
    {
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
