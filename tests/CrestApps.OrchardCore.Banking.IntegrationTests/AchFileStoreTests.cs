using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.SourceAccess;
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
        var seeded = await BankingSeed.BatchAsync(_site, "claim", 10m, 20m);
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
    public async Task ABatchMadeBeforeFilesWereRecorded_GetsOneFile_WhoeverAsksAtOnce_AndIsNotPaidWhileItIsBeingSent()
    {
        // Arrange: the batch is as the version before left it, without a recorded file.
        var seeded = await BankingSeed.BatchAsync(_site, "before-files", 10m, 20m);
        var original = await FileOfAsync(seeded.BatchId);
        await _site.InTenantAsync(async services =>
        {
            var files = services.GetRequiredService<IAchOriginatedFileStore>();
            var entries = services.GetRequiredService<IAchOriginatedEntryStore>();

            foreach (var entry in await entries.ListByFileAsync(original.ItemId))
            {
                await entries.DeleteAsync(entry);
            }

            await files.DeleteAsync(await files.FindByIdAsync(original.ItemId));
        });
        Assert.Null(await FileOfAsync(seeded.BatchId));

        // Act
        var ids = await Task.WhenAll(Enumerable.Range(1, 4).Select(_ => Task.Run(() => _site.InTenantAsync(async services =>
        {
            var batch = await services.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(seeded.BatchId);

            return (await services.GetRequiredService<DisbursementBatchFileRegistrar>().FindOrRegisterAsync(batch)).File.ItemId;
        }))));
        var file = await FileOfAsync(seeded.BatchId);
        var claimed = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().ClaimAsync(file.ItemId, "Nightly"));
        var (settled, reason) = await _site.InTenantAsync(async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var batch = await services.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(seeded.BatchId);

            return (await disbursements.SettleBatchAsync(batch), await disbursements.CheckSettleAsync(batch));
        });

        // Assert
        Assert.All(ids, id => Assert.Equal(file.ItemId, id));
        Assert.Equal((original.ContentHash, original.EntryCount, original.TotalCredits, original.OriginKey), (file.ContentHash, file.EntryCount, file.TotalCredits, file.OriginKey));
        Assert.Equal(2, await _site.InTenantAsync(async services => (await services.GetRequiredService<IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId)).Count));
        Assert.True(claimed.Succeeded, claimed.Message);
        Assert.Equal(0, settled);
        Assert.NotNull(reason);
        Assert.Equal(DisbursementBatchStatus.Released, (await BatchAsync(seeded.BatchId)).Status);
    }

    [Fact]
    public async Task ADownloadedFile_IsNotSent_UntilAPersonSaysOnItsPageThatItWasNotUploaded()
    {
        // Arrange
        var seeded = await BankingSeed.BatchAsync(_site, "downloaded", 10m);
        var file = await FileOfAsync(seeded.BatchId);
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var before = await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken);
        await DownloadAsync(client, $"Admin/banking/ach-files/download/{file.ItemId}", before);
        var refused = await ClaimAsync(file.ItemId);
        var downloaded = await FileOfAsync(seeded.BatchId);
        var page = await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken);
        var fromBatch = await LocationAsync(client, $"Admin/banking/disbursement-batches/download/{seeded.BatchId}", page);
        await PostAsync(client, $"Admin/banking/ach-files/not-uploaded/{file.ItemId}", page);
        var claimed = await ClaimAsync(file.ItemId);

        // Assert: the second download asks first, on the file's page.
        Assert.False(refused.Succeeded);
        Assert.NotNull(downloaded.DownloadedUtc);
        Assert.Equal(TestSiteLogin.UserName, downloaded.DownloadedBy);
        Assert.Contains($"/ach-files/not-uploaded/{file.ItemId}", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"/ach-files/details/{file.ItemId}", fromBatch, StringComparison.OrdinalIgnoreCase);
        Assert.True(claimed.Succeeded, claimed.Message);
    }

    [Fact]
    public async Task AFileBeingSent_IsNotReopened_AndWaitsToBeSentOnceItIs()
    {
        // Arrange
        var seeded = await BankingSeed.BatchAsync(_site, "being-sent", 10m);
        var file = await FileOfAsync(seeded.BatchId);
        var claimToken = (await ClaimAsync(file.ItemId)).File.ClaimToken;

        // Act
        var early = await ReopenAsync(file.ItemId);
        await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<IAchOriginatedFileStore>();
            var stored = await store.FindByIdAsync(file.ItemId);

            stored.TransmissionStartedUtc = stored.TransmissionStartedUtc.Value.AddHours(-1);
            await store.UpdateAsync(stored);
        });
        var waitingBefore = await WaitingAsync();
        var reopened = await ReopenAsync(file.ItemId);
        var waiting = await WaitingAsync();
        var completed = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().CompleteClaimAsync(file.ItemId, claimToken));

        // Assert: the sender that lost the file is told so, and changes nothing.
        Assert.False(early.Succeeded);
        Assert.DoesNotContain(file.ItemId, waitingBefore);
        Assert.True(reopened.Succeeded, reopened.Message);
        Assert.Contains(file.ItemId, waiting);
        Assert.False(completed.Succeeded);
        Assert.Equal(AchFileStatus.Created, (await FileOfAsync(seeded.BatchId)).Status);
    }

    [Fact]
    public async Task AFileTheBankAnswered_CountsAsSent_ThoughNobodyMarkedItSent()
    {
        // Arrange: someone downloaded it, and uploaded it without saying so.
        var seeded = await BankingSeed.BatchAsync(_site, "answered-early", 10m, 20m);
        var file = await FileOfAsync(seeded.BatchId);
        await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().DownloadAsync(file.ItemId));

        // Act: a return the banks argue about changes no payment. A person reviews it.
        var itemId = (await ImportAsync(file, entry => AchReturnFiles.Return(entry, "R61"))).ItemId;
        await _site.InTenantAsync(services => services.GetRequiredService<IAchReturnService>().ReviewAsync(itemId, "Asked the bank", SourceAccessFilter.Unrestricted));
        var claimed = await ClaimAsync(file.ItemId);
        var hasItem = await _site.InTenantAsync(services => services.GetRequiredService<IAchReturnItemStore>().HasForFileAsync(file.ItemId));

        // Assert
        var answered = await FileOfAsync(seeded.BatchId);
        Assert.Equal(AchFileStatus.Transmitted, answered.Status);
        Assert.NotNull(answered.ProcessedUtc);
        Assert.Equal(answered.TransmittedUtc, (await BatchAsync(seeded.BatchId)).DeliveredUtc);
        Assert.True(hasItem);
        Assert.False(claimed.Succeeded);
    }

    [Fact]
    public async Task ALineForAFileThatNeverLeft_WaitsForAPerson_AndKeepsTheFileFromBeingSentUntilThen()
    {
        // Arrange: nobody downloaded or sent it.
        var seeded = await BankingSeed.BatchAsync(_site, "never-left", 10m, 20m);
        var file = await FileOfAsync(seeded.BatchId);

        // Act
        var item = await ImportAsync(file, entry => AchReturnFiles.Return(entry, "R61"));
        var waiting = await FileOfAsync(seeded.BatchId);
        var hasItem = await _site.InTenantAsync(services => services.GetRequiredService<IAchReturnItemStore>().HasForFileAsync(file.ItemId));
        var refused = await ClaimAsync(file.ItemId);
        var answered = await _site.InTenantAsync(services => services.GetRequiredService<IAchReturnService>().ConfirmNotReturnedAsync(item.ItemId, [item.OwnerId], "Asked the bank", SourceAccessFilter.Unrestricted));
        var claimed = await ClaimAsync(file.ItemId);

        // Assert
        Assert.Equal((AchReturnItemStatus.NeedsReview, true), (item.Status, item.CanRetry));
        Assert.Equal((AchFileStatus.Created, null), (waiting.Status, waiting.ProcessedUtc));
        Assert.False(hasItem);
        Assert.False(refused.Succeeded);
        Assert.True(answered.Succeeded, answered.Message);
        Assert.True(claimed.Succeeded, claimed.Message);
    }

    [Fact]
    public async Task TheDownloadOfAFile_AsksFirst_OnItsPageAndInTheList_WhileALineOfTheBankCanBeAboutIt()
    {
        // Arrange: someone who may not see the payment imports the bank's answer about a file nobody downloaded.
        var seeded = await BankingSeed.BatchAsync(_site, "asks-first", 10m, 20m);
        var file = await FileOfAsync(seeded.BatchId);
        var details = $"Admin/banking/ach-files/details/{file.ItemId}";
        var list = $"Admin/banking/ach-files?ProfileId={file.ProfileId}";
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var before = (DownloadOf(await client.GetStringAsync(details, TestContext.Current.CancellationToken), file.ItemId), DownloadOf(await client.GetStringAsync(list, TestContext.Current.CancellationToken), file.ItemId));
        await _site.InTenantAsync(async services =>
        {
            var entry = (await services.GetRequiredService<IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId))[0];

            entry.SourceKind = "Payroll";
            await services.GetRequiredService<IAchOriginatedEntryStore>().UpdateAsync(entry);

            var imported = await services.GetRequiredService<IAchReturnService>().ImportAsync(new AchReturnImportRequest
            {
                Content = AchReturnFiles.Build(AchReturnFiles.Return(entry, "R01")),
                Access = new SourceAccessFilter(["Payroll"], []),
            });

            Assert.Equal(AchReturnItemStatus.Unmatched, Assert.Single(imported.Items).Status);
        });
        var page = await client.GetStringAsync(details, TestContext.Current.CancellationToken);
        var after = (DownloadOf(page, file.ItemId), DownloadOf(await client.GetStringAsync(list, TestContext.Current.CancellationToken), file.ItemId));
        var fromBatch = await LocationAsync(client, $"Admin/banking/disbursement-batches/download/{seeded.BatchId}", page);
        var claimed = await ClaimAsync(file.ItemId);

        // Assert
        Assert.All(new[] { before.Item1, before.Item2 }, link => Assert.DoesNotContain("RemoveUrl", link, StringComparison.Ordinal));
        Assert.All(new[] { after.Item1, after.Item2 }, link => Assert.Contains("data-url-af=\"RemoveUrl UnsafeUrl\"", link, StringComparison.Ordinal));
        Assert.Contains($"/ach-files/details/{file.ItemId}", fromBatch, StringComparison.OrdinalIgnoreCase);
        Assert.False(claimed.Succeeded);
    }

    [Fact]
    public async Task APaymentAReturnNames_IsPaidWithItsBatch_OnlyOnceAPersonSaysOnThePageThatItWasNotReturned()
    {
        // Arrange: the bank names another amount than the payment's.
        var seeded = await BankingSeed.BatchAsync(_site, "held", 10m, 20m);
        var file = await FileOfAsync(seeded.BatchId);
        await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(file.ItemId, "admin"));
        var item = await ImportAsync(file, entry => AchReturnFiles.Return(entry, "R01") with { AmountCents = 9999 });
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var batches = await client.GetStringAsync("Admin/banking/disbursement-batches", TestContext.Current.CancellationToken);
        var review = $"Admin/banking/ach-returns/review/{item.ItemId}";
        var settle = $"Admin/banking/disbursement-batches/settle/{seeded.BatchId}";

        // Act
        await PostAsync(client, settle, batches);
        var before = (await BatchAsync(seeded.BatchId)).Status;
        var page = await client.GetStringAsync(review, TestContext.Current.CancellationToken);
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
            [FieldName(page, "Note")] = "The bank says that it was paid",
        };
        using var unanswered = await client.PostAsync(review, new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
        form[FieldName(page, "NotReturned")] = item.OwnerId;
        using var answered = await client.PostAsync(review, new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
        await PostAsync(client, settle, batches);

        // Assert
        Assert.Equal(DisbursementBatchStatus.Released, before);
        Assert.Contains($"value=\"{item.OwnerId}\"", page, StringComparison.Ordinal);
        Assert.Contains($"/ach-returns/apply-to-payment/{item.ItemId}", page, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Redirect), (unanswered.StatusCode, answered.StatusCode));
        Assert.Equal(DisbursementBatchStatus.Settled, (await BatchAsync(seeded.BatchId)).Status);
        Assert.Equal((AchReturnItemStatus.Reviewed, "The bank says that it was paid"), await _site.InTenantAsync(async services =>
        {
            var stored = await services.GetRequiredService<IAchReturnItemStore>().FindByIdAsync(item.ItemId);

            return (stored.Status, stored.Note);
        }));
    }

    [Fact]
    public async Task ABatchWhoseFileWasNotSent_CannotBeMarkedPaid_OnItsPage()
    {
        // Arrange
        var seeded = await BankingSeed.BatchAsync(_site, "unsent", 10m);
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
        var seeded = await BankingSeed.BatchAsync(_site, "rejected", 10m);
        var file = await FileOfAsync(seeded.BatchId);
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var fromFile = $"Admin/banking/ach-files/download/{file.ItemId}";
        var fromBatch = $"Admin/banking/disbursement-batches/download/{seeded.BatchId}";

        var page = await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken);

        // Act: a link downloads nothing, and the batch leads to the recorded file while it waits.
        using (var link = await client.GetAsync(fromFile, TestContext.Current.CancellationToken))
        {
            Assert.False(link.IsSuccessStatusCode);
        }

        var untouched = await FileOfAsync(seeded.BatchId);
        var waiting = await LocationAsync(client, fromBatch, page, HttpStatusCode.TemporaryRedirect);
        await DownloadAsync(client, fromFile, page);

        var rejected = await _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().RejectAsync(file.ItemId, "Never sent", notProcessed: true));

        // Assert
        Assert.True(rejected.Succeeded, rejected.Message);
        Assert.Contains($"/ach-files/download/{file.ItemId}", waiting, StringComparison.OrdinalIgnoreCase);
        Assert.Null(untouched.DownloadedUtc);
        Assert.Contains($"/ach-files/details/{file.ItemId}", await LocationAsync(client, fromFile, page), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/disbursement-batches", await LocationAsync(client, fromBatch, page), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/ach-files/download/", await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AFileTheBankReturnedAPaymentOf_CannotBeRejected()
    {
        // Arrange
        var seeded = await BankingSeed.BatchAsync(_site, "answered", 10m, 20m);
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

    // Imports what the bank sends back about the file's first payment.
    private Task<AchReturnItem> ImportAsync(AchOriginatedFile file, Func<AchOriginatedEntry, AchReturnFiles.Line> line)
        => _site.InTenantAsync(async services =>
        {
            var entries = await services.GetRequiredService<IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId);
            var imported = await services.GetRequiredService<IAchReturnService>().ImportAsync(new AchReturnImportRequest { Content = AchReturnFiles.Build(line(entries[0])) });

            return Assert.Single(imported.Items);
        });

    // The link that downloads a file.
    private static string DownloadOf(string page, string fileId)
    {
        var link = Regex.Match(page, $"<a[^>]*/ach-files/download/{fileId}[^>]*>", RegexOptions.IgnoreCase);

        Assert.True(link.Success);

        return link.Value;
    }

    // The posted name of a field of a page, which has its editor's prefix.
    private static string FieldName(string page, string name)
        => Regex.Match(page, $"name=\"([^\"]*{name})\"").Groups[1].Value;

    private Task<AchFileActionResult> ClaimAsync(string fileId)
        => _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().ClaimAsync(fileId, "Nightly"));

    private Task<AchFileActionResult> ReopenAsync(string fileId)
        => _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().ReopenAsync(fileId));

    private Task<List<string>> WaitingAsync()
        => _site.InTenantAsync(async services => (await services.GetRequiredService<IAchFileService>().ListWaitingAsync(DisbursementsConstants.AchOwnerKind)).Select(file => file.ItemId).ToList());

    private Task<AchOriginatedFile> FileOfAsync(string batchId)
        => _site.InTenantAsync(services => services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId));

    private Task<DisbursementBatch> BatchAsync(string batchId)
        => _site.InTenantAsync(services => services.GetRequiredService<IDisbursementBatchStore>().ReloadAsync(batchId));

    private static async Task<string> LocationAsync(HttpClient client, string path, string page, HttpStatusCode expected = HttpStatusCode.Redirect)
    {
        using var response = await client.PostAsync(path, Token(page), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);

        return response.Headers.Location.ToString();
    }

    private static async Task DownloadAsync(HttpClient client, string path, string page)
    {
        using var response = await client.PostAsync(path, Token(page), TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.OK, "text/plain"), (response.StatusCode, response.Content.Headers.ContentType?.MediaType));
    }

    private static FormUrlEncodedContent Token(string page)
        => new(new Dictionary<string, string> { ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page) });

    private static async Task PostAsync(HttpClient client, string path, string page)
    {
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
