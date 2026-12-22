using System.Net;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Workflows;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.AchOrigination;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.Workflows.Indexes;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using YesSql;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// A direct deposit batch from its file to the bank's answer, on a real site: the file is recorded, marked sent on the
/// page, and the returns file uploaded there returns the deposit once.
/// </summary>
[Collection(BankingSiteCollection.Name)]
public sealed class DirectDepositFileLifecycleTests
{
    private readonly BankingSiteFixture _site;

    public DirectDepositFileLifecycleTests(BankingSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ABatch_IsRecorded_MarkedSent_AndReturnedOnce_AndEachStepStartsItsWorkflow()
    {
        // Arrange
        await AddWorkflowsAsync();
        var seeded = await BankingSeed.BatchAsync(_site, "lifecycle", 1250.50m, 980.07m);
        var (file, entries) = await FileOfAsync(seeded.BatchId);
        using var client = await _site.Host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);

        // Act: the file is marked sent on its page, twice.
        var details = await client.GetStringAsync($"Admin/banking/ach-files/details/{file.ItemId}", TestContext.Current.CancellationToken);
        await PostAsync(client, $"Admin/banking/ach-files/mark-sent/{file.ItemId}", details);
        var sent = (await FileOfAsync(seeded.BatchId)).File;
        await PostAsync(client, $"Admin/banking/ach-files/mark-sent/{file.ItemId}", details);
        var sentAgain = (await FileOfAsync(seeded.BatchId)).File;

        // The bank's file, uploaded twice, returns the first deposit, corrects the second payee's account, and repeats
        // the return inside itself.
        var returned = AchReturnFiles.Return(entries[0], "R02");
        var content = AchReturnFiles.Build(returned, returned, AchReturnFiles.Notice(entries[1], "C01", "987654321"));
        var first = await UploadAsync(client, content);
        var second = await UploadAsync(client, content);

        // Assert
        Assert.Equal(AchFileStatus.Created, file.Status);
        Assert.Equal((AchFileStatus.Transmitted, TestSiteLogin.UserName), (sent.Status, sent.TransmittedBy));
        Assert.Equal(sent.TransmittedUtc, sentAgain.TransmittedUtc);
        Assert.Contains("1 payment marked returned.", first, StringComparison.Ordinal);
        Assert.Contains("1 notice of change waits", first, StringComparison.Ordinal);
        Assert.Contains("0 payments marked returned.", second, StringComparison.Ordinal);
        Assert.Contains("3 lines were imported before", second, StringComparison.Ordinal);
        Assert.DoesNotContain("987654321", first + second, StringComparison.Ordinal);

        await _site.InTenantAsync(async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementManager>();
            var batch = await services.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(seeded.BatchId);
            var deposit = await disbursements.FindByIdAsync(seeded.DisbursementIds[0]);
            var other = await disbursements.FindByIdAsync(seeded.DisbursementIds[1]);

            Assert.Equal((DisbursementStatus.Returned, "R02"), (deposit.Status, deposit.FailureCode));
            Assert.Equal(DisbursementStatus.Submitted, other.Status);
            Assert.Equal((sent.TransmittedUtc, TestSiteLogin.UserName), (batch.DeliveredUtc, batch.DeliveredBy));

            var (count, items) = await services.GetRequiredService<IAchReturnItemStore>().ListPageAsync(new AchReturnItemQuery { FileId = file.ItemId }, 0, 10);

            Assert.Equal(2, count);
            Assert.Single(items, item => item.Kind == AchReturnItemKind.Return && item.Status == AchReturnItemStatus.Applied);
            Assert.Single(items, item => item.Kind == AchReturnItemKind.NoticeOfChange && item.Status == AchReturnItemStatus.Pending);
        });

        // One workflow per event, though the page was posted twice and the file uploaded twice.
        Assert.Equal((1, 1, 1), (await CountWorkflowsAsync(nameof(AchFileTransmittedEvent)), await CountWorkflowsAsync(nameof(AchReturnReceivedEvent)), await CountWorkflowsAsync(nameof(AchNocReceivedEvent))));

        // The notice corrects the account it is for once a person applies it.
        var list = await client.GetStringAsync($"Admin/banking/ach-returns?FileId={file.ItemId}", TestContext.Current.CancellationToken);
        var noticeId = await _site.InTenantAsync(async services => (await services.GetRequiredService<IAchReturnItemStore>().ListPendingIdsAsync()).Single());
        await PostAsync(client, $"Admin/banking/ach-returns/apply/{noticeId}", list);

        await _site.InTenantAsync(async services =>
        {
            var accounts = services.GetRequiredService<IBankAccountManager>();
            var bankAccounts = services.GetRequiredService<IBankAccountService>();
            var corrected = await accounts.FindByIdAsync(seeded.PayeeAccountIds[1]);
            var untouched = await accounts.FindByIdAsync(seeded.PayeeAccountIds[0]);

            Assert.Equal(("987654321", BankAccountStatus.Unverified), (await bankAccounts.RevealAccountNumberAsync(corrected, "test"), corrected.Status));
            Assert.Equal("123456780", await bankAccounts.RevealAccountNumberAsync(untouched, "test"));
        });
        await AssertAuditTrailAsync();

        // The report counts the return.
        var report = await client.GetStringAsync("Admin/Reports/view/ach-return-rates", TestContext.Current.CancellationToken);
        Assert.Contains("Funding lifecycle", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneGroup_AskedForTwiceAtOnce_GivesOneFile_AndTwoGroupsNeverShareAModifierOrATraceNumber()
    {
        // Arrange
        var (profileId, accountId) = await _site.InTenantAsync(async services =>
        {
            var origin = await BankingSeed.AccountAsync(services, "Funding concurrent", "900111333");
            var payee = await BankingSeed.AccountAsync(services, "Pay account concurrent", "555000111", new CrestApps.OrchardCore.Parties.Models.PartyRef("Staff", "concurrent"));

            return ((await BankingSeed.OriginatorAsync(services, origin, "7123456789")).ItemId, payee.ItemId);
        });

        Task<AchFileCreateResult> CreateAsync(string group)
            => Task.Run(() => _site.InTenantAsync(async services =>
            {
                var profile = await services.GetRequiredService<CrestApps.Core.Services.INamedCatalog<AchOriginatorProfile>>().FindByIdAsync(profileId);

                return await services.GetRequiredService<IAchFileService>().CreateAsync(new AchFileCreateRequest
                {
                    Profile = profile,
                    OwnerKind = "Test",
                    GroupId = group,
                    Batches =
                    {
                        new AchFileCreateBatch
                        {
                            SecCode = "PPD",
                            EffectiveDate = await BankingSeed.ArrivalAsync(services),
                            Entries = [new AchFileCreateEntry { OwnerId = "payment-" + group, BankAccountId = accountId, Name = "Pat Doe", Amount = 10m, IsDebit = true }],
                        },
                    },
                });
            }), TestContext.Current.CancellationToken);

        // Act
        var results = await Task.WhenAll(CreateAsync("one"), CreateAsync("one"), CreateAsync("two"), CreateAsync("three"));

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, string.Join(" ", result.Errors)));
        Assert.Equal(results[0].File.ItemId, results[1].File.ItemId);
        Assert.Equal(results[0].TraceNumbers["payment-one"], results[1].TraceNumbers["payment-one"]);
        Assert.Equal(["A", "B", "C"], results.Select(result => result.File.FileIdModifier).Distinct().Order());
        Assert.Equal(3, results.SelectMany(result => result.TraceNumbers.Values).Distinct().Count());
        await _site.InTenantAsync(async services =>
        {
            var (count, _) = await services.GetRequiredService<IAchOriginatedFileStore>().ListPageAsync(new AchOriginatedFileQuery { ProfileId = profileId }, 0, 10);

            Assert.Equal(3, count);
        });
    }

    [Fact]
    public async Task EachAction_NeedsItsOwnPermission()
    {
        // Arrange: someone who may only see files.
        var seeded = await BankingSeed.BatchAsync(_site, "permissions", 10m);
        var (file, _) = await FileOfAsync(seeded.BatchId);
        await _site.InTenantAsync(async services =>
        {
            var roles = services.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<global::OrchardCore.Security.IRole>>();
            var role = new global::OrchardCore.Security.Role { RoleName = "FileViewer" };

            role.RoleClaims.Add(global::OrchardCore.Security.RoleClaim.Create("AccessAdminPanel"));
            role.RoleClaims.Add(global::OrchardCore.Security.RoleClaim.Create(AchOriginationPermissions.ViewAchFiles.Name));
            await roles.CreateAsync(role);
            await OrchardTestHost.CreateUserAsync(services, "fileviewer", "FileViewer");
        });
        using var client = await _site.Host.CreateClientAsync(userName: "fileviewer", cancellationToken: TestContext.Current.CancellationToken);

        async Task<bool> MayOpenAsync(string path)
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

            return response.IsSuccessStatusCode;
        }

        // Act + Assert
        Assert.True(await MayOpenAsync("Admin/banking/ach-files"));
        Assert.True(await MayOpenAsync($"Admin/banking/ach-files/details/{file.ItemId}"));
        Assert.True(await MayOpenAsync("Admin/banking/ach-returns"));
        Assert.False(await MayOpenAsync($"Admin/banking/ach-files/reject/{file.ItemId}"));
        Assert.False(await MayOpenAsync("Admin/banking/ach-returns/import"));
        Assert.False(await MayOpenAsync("Admin/banking/ach-originators"));

        var page = await client.GetStringAsync("Admin/banking/ach-files", TestContext.Current.CancellationToken);
        await PostAsync(client, $"Admin/banking/ach-files/mark-sent/{file.ItemId}", page);
        await PostAsync(client, $"Admin/banking/ach-files/download/{file.ItemId}", page);
        var untouched = (await FileOfAsync(seeded.BatchId)).File;
        Assert.Equal((AchFileStatus.Created, null), (untouched.Status, untouched.DownloadedUtc));
    }

    private Task<(AchOriginatedFile File, IReadOnlyList<AchOriginatedEntry> Entries)> FileOfAsync(string batchId)
        => _site.InTenantAsync(async services =>
        {
            var file = await services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId);
            var entries = await services.GetRequiredService<IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId);

            return (file, (IReadOnlyList<AchOriginatedEntry>)entries.OrderBy(entry => entry.TraceNumber, StringComparer.Ordinal).ToList());
        });

    private static async Task PostAsync(HttpClient client, string path, string page)
    {
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Forbidden, $"{path} answered {(int)response.StatusCode}.");
    }

    private static async Task<string> UploadAsync(HttpClient client, string content)
    {
        var page = await client.GetStringAsync("Admin/banking/ach-returns/import", TestContext.Current.CancellationToken);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(OrchardTestHost.AntiforgeryToken(page)), "__RequestVerificationToken" },
            { new ByteArrayContent(Encoding.ASCII.GetBytes(content)), "File", "returns.ach" },
        };
        using var response = await client.PostAsync("Admin/banking/ach-returns/import", form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private Task AddWorkflowsAsync()
        => _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<IWorkflowTypeStore>();

            foreach (var name in new[] { nameof(AchFileTransmittedEvent), nameof(AchReturnReceivedEvent), nameof(AchNocReceivedEvent) })
            {
                await store.SaveAsync(new WorkflowType
                {
                    WorkflowTypeId = name,
                    Name = name,
                    IsEnabled = true,
                    Activities = [new ActivityRecord { ActivityId = name + "1", Name = name, IsStart = true, Properties = [] }],
                });
            }
        });

    private Task<int> CountWorkflowsAsync(string workflowTypeId)
        => _site.InTenantAsync(services => services.GetRequiredService<ISession>().QueryIndex<WorkflowIndex>(index => index.WorkflowTypeId == workflowTypeId).CountAsync(TestContext.Current.CancellationToken));

    // Every step is in the Audit Trail and none of it holds an account number.
    private Task AssertAuditTrailAsync()
        => _site.InTenantAsync(async services =>
        {
            var events = (await services.GetRequiredService<ISession>().Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Category == "AchOrigination", collection: AuditTrailEvent.Collection).ListAsync(TestContext.Current.CancellationToken)).ToList();
            var names = events.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);

            Assert.Superset(new HashSet<string>(["AchFileCreated", "AchFileTransmitted", "AchReturnReceived", "AchReturnSettled"], StringComparer.Ordinal), names);

            var text = JsonSerializer.Serialize(events);

            Assert.DoesNotContain("987654321", text, StringComparison.Ordinal);
            Assert.DoesNotContain("123456780", text, StringComparison.Ordinal);
            Assert.DoesNotContain("900111222", text, StringComparison.Ordinal);
        });
}
