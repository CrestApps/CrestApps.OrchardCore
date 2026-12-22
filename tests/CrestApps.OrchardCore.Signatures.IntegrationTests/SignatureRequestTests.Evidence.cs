using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Core.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Waivers;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Signatures.IntegrationTests;

/// <summary>
/// What keeps signature evidence whole: the signed copy, what follows a signature when something fails, a text changed
/// afterwards, the address of the signing page, and who may see it all.
/// </summary>
public sealed partial class SignatureRequestTests
{
    [Fact]
    public async Task TheSignedCopy_OfARecordWithATimeline_SurvivesTheCleanUpOfOrphanFiles()
    {
        // Arrange: a signed document of a kind of record that has a timeline.
        var owner = new RecordRef(TimedRecordAccess.Kind, Guid.NewGuid().ToString("n"));
        var created = await CreateAsync(owner, "Olga Orphan");
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, "Olga Orphan"));

        // Act: two days later, the timeline removes the files of its records that no entry keeps.
        await _site.InTenantAsync(async services =>
        {
            IEnumerable<ITimelineAccessProvider> kinds = [new TimedRecordAccess()];
            var sweeper = ActivatorUtilities.CreateInstance<TimelineOrphanFileSweeper>(services, kinds, new LaterClock(services.GetRequiredService<IClock>(), TimeSpan.FromDays(2)));

            await sweeper.SweepAsync(TestContext.Current.CancellationToken);
        });

        // Assert: the copy is still there, and is the file made when it was signed.
        var (request, integrity) = await _site.InTenantAsync(async services =>
        {
            var stored = await services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(created.Request.ItemId, TestContext.Current.CancellationToken);

            return (stored, await services.GetRequiredService<ISignatureCertificateService>().VerifyAsync(stored, TestContext.Current.CancellationToken));
        });

        Assert.NotNull(request.CertificateAttachmentId);
        Assert.True(integrity.IsCertificateIntact);
        Assert.Contains("kept with its signature request", await TimelineTextAsync(owner), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnObserverThatFails_LosesNothing_AndIsToldAgain(bool whenSaving)
    {
        // Arrange
        var name = whenSaving ? "Willa Write" : "Thea Throw";
        var owner = new RecordRef("TestRecord", Guid.NewGuid().ToString("n"));
        var created = await CreateAsync(owner, name);
        _site.Faults.ObserverThrowsFor = whenSaving ? null : name;
        _site.Faults.ObserverWriteFailsFor = whenSaving ? name : null;

        // Act
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, name));

        // Assert: signed, with its copy and its timeline, and only the failed observer is still to be told.
        var signed = await FindAsync(created.Request.ItemId);
        Assert.Equal(SignatureRequestStatus.Signed, signed.Status);
        Assert.NotNull(signed.CertificateAttachmentId);
        Assert.NotEqual("Mine", signed.Message);
        Assert.Contains($"signed by {name}", await TimelineTextAsync(owner), StringComparison.Ordinal);

        var left = Assert.Single(await OutstandingAsync(signed));
        Assert.Equal((typeof(FaultyObserver).FullName, SignatureRequestEvent.Signed, LeasedWorkItemStatus.Pending, 1), (left.Observer, left.Event, left.Status, left.AttemptCount));
        Assert.False(string.IsNullOrEmpty(left.LastError));

        // The admin page says so. Once the observer works again, the background task tells it, and only it.
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        Assert.Contains("data-signature-outstanding", await admin.GetStringAsync($"Admin/signatures/requests/{signed.ItemId}", TestContext.Current.CancellationToken), StringComparison.Ordinal);

        _site.Faults.ObserverThrowsFor = _site.Faults.ObserverWriteFailsFor = null;
        await MakeDueAsync(left.ItemId);
        await RunBackgroundTaskAsync();

        Assert.Empty(await OutstandingAsync(signed));
        Assert.Equal(1, CountOf($"signed by {name}", await TimelineTextAsync(owner)));
    }

    [Fact]
    public async Task ACertificateThatCantBeKept_KeepsTheSignature_AndIsMadeLater()
    {
        // Arrange
        var created = await CreateAsync(new RecordRef("TestRecord", Guid.NewGuid().ToString("n")), "Cato Copy");
        _site.Faults.CertificateFailsFor = "Cato Copy";

        // Act
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, "Cato Copy"));

        // Assert: signed without its copy.
        var signed = await FindAsync(created.Request.ItemId);
        Assert.Equal((SignatureRequestStatus.Signed, "Cato Copy", null), (signed.Status, signed.Evidence?.SignerName, signed.CertificateAttachmentId));
        Assert.True(Assert.Single(await OutstandingAsync(signed)).IsCertificate);

        // The page offers to try again, which makes the copy.
        _site.Faults.CertificateFailsFor = null;
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var page = await admin.GetStringAsync($"Admin/signatures/requests/{signed.ItemId}", TestContext.Current.CancellationToken);
        using var retried = await admin.PostAsync($"Admin/signatures/requests/{signed.ItemId}/finish", Form(page), TestContext.Current.CancellationToken);

        var finished = await FindAsync(signed.ItemId);
        Assert.Equal(HttpStatusCode.Redirect, retried.StatusCode);
        Assert.NotNull(finished.CertificateAttachmentId);
        Assert.NotNull(finished.CertificateSha256);
        Assert.Empty(await OutstandingAsync(finished));
    }

    [Fact]
    public async Task ARequest_IsSavedBeforeAnyoneHearsOfIt()
    {
        // Act
        var created = await CreateAsync(new RecordRef("TestRecord", "saved-first"), "Sage Saved");

        // Assert
        Assert.True(_site.Faults.SavedWhenTold[created.Request.ItemId]);
        Assert.Empty(await OutstandingAsync(created.Request));
    }

    [Fact]
    public async Task ATextChangedAfterItWasSigned_IsReported_AndNeverPrintedAsSigned()
    {
        // Arrange: signed, then the text kept was changed behind the service's back.
        var created = await CreateAsync(new RecordRef("TestRecord", "tampered-signed"), "Tara Tampered");
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, "Tara Tampered"));
        await ChangeAsync(created.Request.ItemId, request => request.DocumentText = "<p>The work is done whenever.</p>");
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);

        // Act
        var page = await admin.GetStringAsync($"Admin/signatures/requests/{created.Request.ItemId}", TestContext.Current.CancellationToken);
        using var kept = await admin.GetAsync($"Admin/signatures/requests/{created.Request.ItemId}/signed-copy", TestContext.Current.CancellationToken);
        var rendered = await RenderAsync();

        // Assert: the page warns, the copy made at the time is still served, and no new one is made of the other text.
        Assert.Contains("data-signature-tampered", page, StringComparison.Ordinal);
        Assert.Equal("application/pdf", kept.Content.Headers.ContentType?.MediaType);
        Assert.Null(rendered);

        // Without the copy made at the time there is none to download.
        await ChangeAsync(created.Request.ItemId, request => request.CertificateAttachmentId = null);
        using var gone = await admin.GetAsync($"Admin/signatures/requests/{created.Request.ItemId}/signed-copy", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, gone.StatusCode);

        Task<SignatureCertificate> RenderAsync()
            => _site.InTenantAsync(async services => await services.GetRequiredService<ISignatureCertificateService>().RenderAsync(await services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(created.Request.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SigningAndDecliningAtOnce_KeepsOneAnswer()
    {
        for (var round = 0; round < 3; round++)
        {
            // Arrange: the page is open in two browsers.
            var created = await CreateAsync(new RecordRef("TestRecord", Guid.NewGuid().ToString("n")), "Dana Divided");
            using var signer = await _site.CreateClientAsync();
            using var decliner = await _site.CreateClientAsync();
            var (signAddress, signPage) = await OpenAsync(signer, created.Token);
            var (declineAddress, declinePage) = await OpenAsync(decliner, created.Token);

            // Act
            await Task.WhenAll(
                PostSignAsync(signer, signAddress, signPage, "Dana Divided"),
                decliner.PostAsync($"{declineAddress}/decline", Form(declinePage), TestContext.Current.CancellationToken));

            // Assert: one of them, whole.
            var stored = await FindAsync(created.Request.ItemId);
            var timeline = await TimelineTextAsync(created.Request.Owner);
            Assert.Contains(stored.Status, new[] { SignatureRequestStatus.Signed, SignatureRequestStatus.Declined });
            Assert.Equal(stored.Status == SignatureRequestStatus.Signed, stored.Evidence is not null);
            Assert.Equal(stored.Status == SignatureRequestStatus.Signed, stored.CertificateAttachmentId is not null);
            Assert.NotEqual(timeline.Contains("signed by", StringComparison.Ordinal), timeline.Contains("declined", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task TheAddressOfThePage_DoesNotHoldTheToken_AndEveryLinkOpensItsOwnDocument()
    {
        // Arrange: two requests, and a link that was replaced, opened in one browser.
        var one = await CreateAsync(new RecordRef("TestRecord", "tab-one"), "Una One");
        var two = await CreateAsync(new RecordRef("TestRecord", "tab-two"), "Tuva Two");
        var renewed = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().RenewLinkAsync(two.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken));
        using var browser = await _site.CreateClientAsync();
        using var elsewhere = await _site.CreateClientAsync();

        // Act
        using var opened = await browser.GetAsync($"sign/{one.Token}", TestContext.Current.CancellationToken);
        var (oneAddress, onePage) = await OpenAsync(browser, one.Token);
        var (oldAddress, oldPage) = await OpenAsync(browser, two.Token);
        var (twoAddress, twoPage) = await OpenAsync(browser, renewed.Token);
        var oneAgain = await browser.GetStringAsync(oneAddress, TestContext.Current.CancellationToken);
        var stolen = await elsewhere.GetStringAsync(oneAddress, TestContext.Current.CancellationToken);
        using var stolenCopy = await elsewhere.GetAsync($"{oneAddress}/signed-copy", TestContext.Current.CancellationToken);

        // Assert: the token is in a cookie the page can't read, and nowhere on the page.
        var cookie = Assert.Single(opened.Headers.GetValues("Set-Cookie"), value => value.Contains(one.Token, StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/sign", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.True(opened.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", Assert.Single(opened.Headers.GetValues("Referrer-Policy")));
        Assert.DoesNotContain(one.Token, oneAddress, StringComparison.Ordinal);
        Assert.DoesNotContain(one.Token, onePage, StringComparison.Ordinal);

        // Each link opens its own page, side by side.
        Assert.Equal(3, new[] { oneAddress, oldAddress, twoAddress }.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("Una One", oneAgain, StringComparison.Ordinal);
        Assert.Contains("data-signature-page=\"Replaced\"", oldPage, StringComparison.Ordinal);
        Assert.Contains("Tuva Two", twoPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Una One", twoPage, StringComparison.Ordinal);

        // The address alone opens nothing.
        Assert.DoesNotContain("Una One", stolen, StringComparison.Ordinal);
        Assert.DoesNotContain("data-signature-form", stolen, StringComparison.Ordinal);
        Assert.Contains("Open your link again", stolen, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, stolenCopy.StatusCode);

        // The first document is signed while the second is open.
        using var signed = await PostSignAsync(browser, oneAddress, oneAgain, "Una One");
        Assert.Equal(SignatureRequestStatus.Signed, (await FindAsync(one.Request.ItemId)).Status);
        Assert.Equal(SignatureRequestStatus.Pending, (await FindAsync(two.Request.ItemId)).Status);
    }

    [Fact]
    public async Task ANewLink_LastsAsLongAsTheFirst()
    {
        // Arrange: a request that asked for an hour, on a site whose links last longer.
        var created = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().CreateAsync(new SignatureRequestCreate
        {
            Owner = new RecordRef("TestRecord", "one-hour"),
            DocumentTitle = "Service agreement",
            DocumentText = DocumentHtml,
            DocumentIsHtml = true,
            Lifetime = TimeSpan.FromHours(1),
            Signer = new SignatureSigner { Name = "Hugo Hour" },
        }, TestContext.Current.CancellationToken));

        // Act
        var renewed = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().RenewLinkAsync(created.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken));

        // Assert
        Assert.InRange(renewed.Request.ExpiresUtc - DateTime.UtcNow, TimeSpan.FromMinutes(55), TimeSpan.FromMinutes(61));
    }

    [Fact]
    public async Task AUserWithoutThePermission_SeesAndChangesNoRequest()
    {
        // Arrange: someone who may open the admin, but not signature requests.
        var created = await CreateAsync(new RecordRef("TestRecord", "forbidden"), "Fay Forbidden");
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, "Fay Forbidden"));
        var waiting = await CreateAsync(new RecordRef("TestRecord", "forbidden-waiting"), "Fay Forbidden");
        var user = await CreateStaffAsync();
        using var client = await _site.CreateClientAsync(user);
        var token = Form(await client.GetStringAsync("Admin", TestContext.Current.CancellationToken));
        var signed = await FindAsync(created.Request.ItemId);

        // Act
        var answers = new List<HttpResponseMessage>
        {
            await client.GetAsync("Admin/signatures/requests", TestContext.Current.CancellationToken),
            await client.GetAsync($"Admin/signatures/requests/{created.Request.ItemId}", TestContext.Current.CancellationToken),
            await client.GetAsync($"Admin/signatures/requests/{created.Request.ItemId}/signed-copy", TestContext.Current.CancellationToken),
            await client.GetAsync($"attachments/{signed.CertificateAttachmentId}", TestContext.Current.CancellationToken),
            await client.PostAsync($"Admin/signatures/requests/{waiting.Request.ItemId}/revoke", token, TestContext.Current.CancellationToken),
            await client.PostAsync($"Admin/signatures/requests/{created.Request.ItemId}/finish", token, TestContext.Current.CancellationToken),
        };

        // Assert
        foreach (var answer in answers)
        {
            Assert.False(answer.IsSuccessStatusCode, $"{answer.RequestMessage.RequestUri} answered {answer.StatusCode}.");
            Assert.DoesNotContain("Fay Forbidden", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            answer.Dispose();
        }

        Assert.Equal(SignatureRequestStatus.Pending, (await FindAsync(waiting.Request.ItemId)).Status);
    }

    [Fact]
    public async Task TheSignedCopy_IsReadByWhoMayReadTheRequestAndTheRecord_AndChangedByNoOne()
    {
        // Arrange
        var created = await CreateAsync(new RecordRef("TestRecord", Guid.NewGuid().ToString("n")), "Abel Access");
        var staff = await CreateStaffAsync();

        // Act
        var (admin, other, manage) = await _site.InTenantAsync(async services =>
        {
            var access = services.GetServices<IAttachmentAccessProvider>().Single(provider => provider.OwnerKind == SignaturesConstants.RecordKind);
            var users = services.GetRequiredService<global::OrchardCore.Users.Services.IUserService>();
            var administrator = await PrincipalAsync(users, TestSiteLogin.UserName);

            return (
                await access.CanViewAsync(administrator, CopiesOf(created), TestContext.Current.CancellationToken),
                await access.CanViewAsync(await PrincipalAsync(users, staff), CopiesOf(created), TestContext.Current.CancellationToken),
                await access.CanManageAsync(administrator, CopiesOf(created), TestContext.Current.CancellationToken));
        });

        // Assert
        Assert.Equal((true, false, false), (admin, other, manage));

        static async Task<ClaimsPrincipal> PrincipalAsync(global::OrchardCore.Users.Services.IUserService users, string userName)
            => await users.CreatePrincipalAsync(await users.GetUserAsync(userName));
    }

    [Fact]
    public async Task AWaiverWithAnOpenLink_IsNotDeleted_AndADeletedOnesLinksStopWorking()
    {
        // Arrange: a waiver with a link that waits for a signature.
        var documentId = await CreateWaiverAsync("Trip waiver");
        var link = await SendWaiverAsync(documentId, "Lena Link");
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var token = Form(await admin.GetStringAsync("Admin/waivers", TestContext.Current.CancellationToken));

        // Act
        await admin.PostAsync($"Admin/waivers/delete/{documentId}", token, TestContext.Current.CancellationToken);
        var refused = await FindWaiverAsync(documentId);

        // Something else deletes it all the same, such as another module.
        await _site.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();
            await manager.DeleteAsync(await manager.FindByIdAsync(documentId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.NotNull(refused);
        Assert.Null(await FindWaiverAsync(documentId));
        Assert.Equal(SignatureRequestStatus.Revoked, (await FindAsync(link.Request.ItemId)).Status);
    }

    [Fact]
    public async Task AWaiverSignedThroughALink_IsRecordedOnce_HoweverOftenItIsRecorded()
    {
        // Arrange
        var documentId = await CreateWaiverAsync("Pool waiver");
        var link = await SendWaiverAsync(documentId, "Otis Once");
        await _site.InTenantAsync(services => SignInScopeAsync(services, link.Token, "Otis Once"));

        // Act: the observer is told again.
        await _site.InTenantAsync(async services =>
        {
            var request = await services.GetRequiredService<ISignatureRequestService>().FindAsync(link.Request.ItemId, TestContext.Current.CancellationToken);

            foreach (var observer in services.GetServices<ISignatureObserver>().Where(observer => observer.GetType().Namespace.Contains("Waivers", StringComparison.Ordinal)))
            {
                await observer.SignedAsync(request, TestContext.Current.CancellationToken);
            }
        });

        // Assert
        var count = await _site.InTenantAsync(services => services.GetRequiredService<WaiverSignatureStore>().CountForDocumentAsync(documentId, TestContext.Current.CancellationToken));
        Assert.Equal(1, count);

        // Once it is signed, the waiver is a record.
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        await admin.PostAsync($"Admin/waivers/delete/{documentId}", Form(await admin.GetStringAsync("Admin/waivers", TestContext.Current.CancellationToken)), TestContext.Current.CancellationToken);
        Assert.NotNull(await FindWaiverAsync(documentId));
    }

    private Task<string> CreateWaiverAsync(string name)
        => _site.InTenantAsync(async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = name,
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>I take part at my own risk.</p>", PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            return document.ItemId;
        });

    private Task<SignatureRequestResult> SendWaiverAsync(string documentId, string signerName)
        => _site.InTenantAsync(async services =>
        {
            var result = await services.GetRequiredService<IWaiverSigningLinkService>().CreateAsync(new WaiverSigningLinkCreate
            {
                DocumentId = documentId,
                SignedFor = new PartyRef(PartyKinds.Customer, "customer-" + documentId),
                SignerName = signerName,
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result;
        });

    private Task<WaiverDocument> FindWaiverAsync(string documentId)
        => _site.InTenantAsync(async services => await services.GetRequiredService<WaiverDocumentStore>().FindByIdAsync(documentId, TestContext.Current.CancellationToken));

    private async Task<string> CreateStaffAsync()
    {
        var userName = "staff" + Guid.NewGuid().ToString("n")[..8];

        await _site.InTenantAsync(services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "SignaturesTestRole",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Roles",
                ["Roles"] = new JsonArray(new JsonObject
                {
                    ["Name"] = "FrontDesk",
                    ["Description"] = "Opens the admin only",
                    ["PermissionBehavior"] = "Add",
                    ["Permissions"] = new JsonArray("AccessAdminPanel"),
                }),
            }),
        }));
        await _site.InTenantAsync(services => OrchardTestHost.CreateUserAsync(services, userName, "FrontDesk"));

        return userName;
    }

    private Task ChangeAsync(string requestId, Action<SignatureRequest> change)
        => _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SignatureRequestStore>();
            var request = await store.FindByIdAsync(requestId, TestContext.Current.CancellationToken);
            change(request);
            await store.UpdateAsync(request, TestContext.Current.CancellationToken);
        });

    private Task<IReadOnlyList<SignatureWork>> OutstandingAsync(SignatureRequest request)
        => _site.InTenantAsync(async services =>
        {
            var stored = await services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(request.ItemId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<SignatureFollowUps>().ListOutstandingAsync(stored, TestContext.Current.CancellationToken);
        });

    private Task MakeDueAsync(string workId)
        => _site.InTenantAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var work = await session.Query<SignatureWork, CrestApps.OrchardCore.YesSql.Core.WorkQueues.LeasedWorkItemIndex>(index => index.ItemId == workId, collection: SignatureWork.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
            work.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);
            await session.SaveAsync(work, collection: SignatureWork.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        });

    private Task RunBackgroundTaskAsync()
        => _site.InTenantAsync(services => services.GetServices<IBackgroundTask>()
            .Single(task => task.GetType().Name == "SignatureFollowUpBackgroundTask")
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    private static int CountOf(string text, string within)
        => within.Split(text).Length - 1;

    private static FormUrlEncodedContent Form(string page)
        => new(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        });

    private sealed class TimedRecordAccess : ITimelineAccessProvider
    {
        public const string Kind = "TimedTestRecord";

        public string SubjectKind => Kind;

        public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }
}
