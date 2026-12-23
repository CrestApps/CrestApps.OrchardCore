using System.Net;
using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Waivers;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Signatures.IntegrationTests;

/// <summary>
/// A signature request from the link to the certificate, on a real site: the public signing page signs once without an
/// account, keeps the evidence, keeps the certificate PDF with the request and writes the record's timeline; a used,
/// revoked, replaced, expired, invalid or someone else's link says so; and a waiver sent as a link is recorded for the
/// person it was sent for.
/// </summary>
public sealed partial class SignatureRequestTests : IClassFixture<SignaturesSiteFixture>
{
    private const string DocumentHtml = "<p>The work is done as agreed.</p>";

    private readonly SignaturesSiteFixture _site;

    public SignatureRequestTests(SignaturesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SigningThroughTheLink_KeepsTheEvidence_StoresTheCertificate_AndWritesTheTimeline()
    {
        // Arrange
        var owner = new RecordRef("TestRecord", Guid.NewGuid().ToString("n"));
        var created = await CreateAsync(owner, "Pat Signer");
        using var client = await _site.CreateClientAsync();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SignaturesTests/1.0");

        // Act
        var (address, page) = await OpenAsync(client, created.Token);
        var signed = await PostSignAsync(client, address, page, "Pat Signer");
        var again = await PostSignAsync(client, address, page, "Pat Signer");
        var copy = await client.GetAsync($"{address}/signed-copy", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Service agreement", page, StringComparison.Ordinal);
        Assert.Contains("data-signature-consent", page, StringComparison.Ordinal);
        Assert.True(signed.IsSuccessStatusCode || signed.StatusCode == HttpStatusCode.Redirect, $"Signing answered {signed.StatusCode}.");
        Assert.Contains("data-signature-page=\"Signed\"", await again.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, copy.StatusCode);
        Assert.Equal("application/pdf", copy.Content.Headers.ContentType?.MediaType);

        var (request, attachments, pdf, timeline) = await _site.InTenantAsync(async services =>
        {
            var stored = await services.GetRequiredService<ISignatureRequestService>().FindAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
            var files = await services.GetRequiredService<IAttachmentService>().ListAsync(CopiesOf(created), TestContext.Current.CancellationToken);
            var bytes = files.Count == 0 ? [] : await services.GetRequiredService<IAttachmentService>().ReadAsync(files[0], TestContext.Current.CancellationToken);
            var entries = await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery { Subject = owner, IncludeInternal = true }, TestContext.Current.CancellationToken);

            return (stored, files, bytes, entries);
        });

        Assert.Equal(SignatureRequestStatus.Signed, request.Status);
        Assert.Equal(AssentMethod.Typed, request.Evidence.Method);
        Assert.Equal("Pat Signer", request.Evidence.TypedName);
        Assert.Equal(AssentHashing.Sha256(request.DocumentText), request.Evidence.DocumentSha256);
        Assert.Equal(RemoteAddressStorageMode.Hashed, request.Evidence.Address?.Mode);
        Assert.Equal("SignaturesTests/1.0", request.Evidence.UserAgent);
        Assert.Equal(created.Request.ItemId, request.Evidence.SignatureRequestId);
        Assert.Equal(request.CertificateAttachmentId, Assert.Single(attachments).ItemId);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pdf)), request.CertificateSha256);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(2, timeline.Entries.Count);
    }

    [Fact]
    public async Task ALinkThatCantBeSigned_SaysWhy()
    {
        // Arrange: revoked, replaced by a newer link, expired, and a token that was never made.
        var revoked = await CreateAsync(new RecordRef("TestRecord", "revoked"), "Robin Revoked");
        var replaced = await CreateAsync(new RecordRef("TestRecord", "replaced"), "Rene Replaced");
        var expired = await CreateAsync(new RecordRef("TestRecord", "expired"), "Eli Expired");

        await _site.InTenantAsync(async services =>
        {
            var requests = services.GetRequiredService<ISignatureRequestService>();
            await requests.RevokeAsync(revoked.Request.ItemId, "admin", "Sent by mistake.", TestContext.Current.CancellationToken);
            await requests.RenewLinkAsync(replaced.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken);

            await ExpireAsync(services, expired.Request.ItemId);
        });

        using var client = await _site.CreateClientAsync();

        // Act
        var pages = new Dictionary<string, string>
        {
            [nameof(SignatureLinkState.Revoked)] = (await OpenAsync(client, revoked.Token)).Page,
            [nameof(SignatureLinkState.Replaced)] = (await OpenAsync(client, replaced.Token)).Page,
            [nameof(SignatureLinkState.Expired)] = (await OpenAsync(client, expired.Token)).Page,
            [nameof(SignatureLinkState.Invalid)] = await client.GetStringAsync("sign/not-a-token", TestContext.Current.CancellationToken),
        };

        // Assert
        foreach (var (state, page) in pages)
        {
            Assert.Contains($"data-signature-page=\"{state}\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain("data-signature-form", page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ALinkForSomeoneElse_IsNotOfferedToTheSignedInUser()
    {
        // Arrange
        var created = await CreateAsync(new RecordRef("TestRecord", "someone-else"), "Sam Someone", "sam@example.com");
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);

        // Act
        var (address, page) = await OpenAsync(admin, created.Token);

        // Assert: the page says it is for someone else, and nothing about whom or what.
        Assert.Contains("data-signature-page=\"WrongPerson\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Someone", page, StringComparison.Ordinal);
        Assert.DoesNotContain("sam@example.com", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Service agreement", page, StringComparison.Ordinal);

        // Once signed, the signed copy is no more theirs than the document was.
        await _site.InTenantAsync(services => SignInScopeAsync(services, created.Token, "Sam Someone"));
        var signedPage = (await OpenAsync(admin, created.Token)).Page;
        using var copy = await admin.GetAsync($"{address}/signed-copy", TestContext.Current.CancellationToken);
        Assert.Contains("data-signature-page=\"WrongPerson\"", signedPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Someone", signedPage, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, copy.StatusCode);
    }

    [Fact]
    public async Task TwoSubmitsOfOneLinkAtOnce_SignOnce()
    {
        // Arrange: two browsers with the page of one link open.
        var owner = new RecordRef("TestRecord", Guid.NewGuid().ToString("n"));
        var created = await CreateAsync(owner, "Toni Twice");
        using var first = await _site.CreateClientAsync();
        using var second = await _site.CreateClientAsync();
        first.DefaultRequestHeaders.UserAgent.ParseAdd("First/1.0");
        second.DefaultRequestHeaders.UserAgent.ParseAdd("Second/1.0");
        var (firstAddress, firstPage) = await OpenAsync(first, created.Token);
        var (secondAddress, secondPage) = await OpenAsync(second, created.Token);

        // Act
        var answers = await Task.WhenAll(
            PostSignAsync(first, firstAddress, firstPage, "Toni Twice"),
            PostSignAsync(second, secondAddress, secondPage, "Toni Twice"));

        // Assert: one signed and is sent back to the page, the other is told it is signed; one signature and one
        // certificate were kept, and the timeline has one signing.
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Redirect);
        var other = Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Contains("data-signature-page=\"Signed\"", await other.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        var (request, files, entries) = await _site.InTenantAsync(async services => (
            await services.GetRequiredService<ISignatureRequestService>().FindAsync(created.Request.ItemId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<IAttachmentService>().ListAsync(CopiesOf(created), TestContext.Current.CancellationToken),
            await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery { Subject = owner, IncludeInternal = true }, TestContext.Current.CancellationToken)));

        Assert.Equal(SignatureRequestStatus.Signed, request.Status);
        Assert.Equal(request.CertificateAttachmentId, Assert.Single(files).ItemId);
        Assert.Single(entries.Entries, entry => entry.Body.Contains("signed by", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANewLinkMadeWhileThePersonSigns_NeverUndoesTheSignature()
    {
        // Arrange
        var created = await CreateAsync(new RecordRef("TestRecord", "renew-race"), "Remy Race");

        // Act: the admin's request read the request as waiting, and the person signs before the new link is made.
        var renewed = await _site.InTenantAsync(async services =>
        {
            var requests = services.GetRequiredService<ISignatureRequestService>();
            var read = await requests.FindAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
            Assert.Equal(SignatureRequestStatus.Pending, read.Status);

            await _site.InTenantAsync(other => SignInScopeAsync(other, created.Token, "Remy Race"));

            return await requests.RenewLinkAsync(created.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken);
        });

        // Assert
        var stored = await FindAsync(created.Request.ItemId);
        Assert.False(renewed.Succeeded);
        Assert.Null(renewed.Token);
        Assert.Equal(SignatureRequestStatus.Signed, stored.Status);
        Assert.Equal("Remy Race", stored.Evidence?.SignerName);
    }

    [Fact]
    public async Task AReplacedLink_TellsNothingAboutTheSignature_AndOpensNoSignedCopy()
    {
        // Arrange: the first link was replaced, and the person signed through the second.
        var created = await CreateAsync(new RecordRef("TestRecord", "replaced-signed"), "Nico Newer");
        var renewed = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().RenewLinkAsync(created.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken));
        await _site.InTenantAsync(services => SignInScopeAsync(services, renewed.Token, "Nico Newer"));
        using var client = await _site.CreateClientAsync();

        // Act
        var (address, page) = await OpenAsync(client, created.Token);
        var (currentAddress, _) = await OpenAsync(client, renewed.Token);
        using var copy = await client.GetAsync($"{address}/signed-copy", TestContext.Current.CancellationToken);
        using var currentCopy = await client.GetAsync($"{currentAddress}/signed-copy", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("data-signature-page=\"Replaced\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nico Newer", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Service agreement", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, copy.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentCopy.StatusCode);
        Assert.True(currentCopy.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData(SignatureLinkState.Expired)]
    [InlineData(SignatureLinkState.Revoked)]
    [InlineData(SignatureLinkState.Declined)]
    [InlineData(SignatureLinkState.Replaced)]
    public async Task AFormOpenedWhileTheLinkWorked_CantSignOnceItNoLongerDoes(SignatureLinkState state)
    {
        // Arrange: the person has the form open when the request closes.
        var created = await CreateAsync(new RecordRef("TestRecord", "late-" + state), "Lou Late");
        using var client = await _site.CreateClientAsync();
        var (address, page) = await OpenAsync(client, created.Token);
        Assert.Contains("data-signature-form", page, StringComparison.Ordinal);

        await _site.InTenantAsync(async services =>
        {
            var requests = services.GetRequiredService<ISignatureRequestService>();

            switch (state)
            {
                case SignatureLinkState.Expired:
                    await ExpireAsync(services, created.Request.ItemId);
                    break;
                case SignatureLinkState.Revoked:
                    await requests.RevokeAsync(created.Request.ItemId, "admin", null, TestContext.Current.CancellationToken);
                    break;
                case SignatureLinkState.Declined:
                    await requests.DeclineAsync(created.Token, "No, thank you.", cancellationToken: TestContext.Current.CancellationToken);
                    break;
                default:
                    await requests.RenewLinkAsync(created.Request.ItemId, sendEmail: false, TestContext.Current.CancellationToken);
                    break;
            }
        });

        // Act
        using var answer = await PostSignAsync(client, address, page, "Lou Late");

        // Assert
        var stored = await FindAsync(created.Request.ItemId);
        Assert.Contains($"data-signature-page=\"{state}\"", await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Null(stored.Evidence);
        Assert.NotEqual(SignatureRequestStatus.Signed, stored.Status);
        Assert.Null(stored.CertificateAttachmentId);
    }

    [Fact]
    public async Task ATextThatIsEmptyOnceCleaned_IsNotSent()
    {
        // Act
        var result = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().CreateAsync(new SignatureRequestCreate
        {
            Owner = new RecordRef("TestRecord", "empty"),
            DocumentTitle = "Nothing to read",
            DocumentText = "<script>alert(1)</script>",
            DocumentIsHtml = true,
            Signer = new SignatureSigner { Name = "Emmy Empty" },
        }, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(result.Token);
    }

    [Fact]
    public async Task ATextThatNoLongerMatchesItsHash_CantBeSigned()
    {
        // Arrange: the text kept was changed behind the service's back.
        var created = await CreateAsync(new RecordRef("TestRecord", "tampered"), "Tam Per");
        await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SignatureRequestStore>();
            var request = await store.FindByIdAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
            request.DocumentText = "<p>The work is done whenever.</p>";
            await store.UpdateAsync(request, TestContext.Current.CancellationToken);
        });

        // Act
        var result = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().SignAsync(created.Token, Typed("Tam Per"), TestContext.Current.CancellationToken));

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null((await FindAsync(created.Request.ItemId)).Evidence);
    }

    [Fact]
    public async Task AnErasure_KeepsWhatWasSignedWithItsEvidence_AndRevokesAndClearsWhatWasNot()
    {
        // Arrange: one person signed one document and has another waiting.
        const string email = "erin.erase@example.com";
        var signed = await CreateAsync(new RecordRef("TestRecord", "erase-signed"), "Erin Erase", email);
        var waiting = await CreateAsync(new RecordRef("TestRecord", "erase-waiting"), "Erin Erase", email);
        var other = await CreateAsync(new RecordRef("TestRecord", "erase-other"), "Olly Other", "olly@example.com");
        await _site.InTenantAsync(services => SignInScopeAsync(services, signed.Token, "Erin Erase"));

        // Act
        var (exported, result) = await _site.InTenantAsync(async services =>
        {
            var personalData = services.GetRequiredService<IPersonalDataService>();
            var export = await personalData.ExportAsync(new PersonalDataSubject(email: "Erin.Erase@example.com"), TestContext.Current.CancellationToken);

            return (export, await personalData.AnonymizeAsync(new PersonalDataSubject(email: "Erin.Erase@example.com"), "[erased]", TestContext.Current.CancellationToken));
        });

        // Assert: the export lists both; the signed one is still proof of who signed what, and the result says so.
        Assert.Equal(2, exported.Records.Count(record => record.Kind == SignaturesConstants.RecordKind));
        Assert.Equal(1, result.Records[SignaturesConstants.RecordKind]);
        Assert.Contains(result.Warnings, warning => warning.Contains("signed documents were kept", StringComparison.Ordinal));

        // So do the timelines: the one of the signed document keeps the name, and says so; the other forgets it.
        Assert.Contains(result.Warnings, warning => warning.Contains("still name the person", StringComparison.Ordinal));
        Assert.Contains("Erin Erase", await TimelineTextAsync(signed.Request.Owner), StringComparison.Ordinal);
        Assert.Contains("[erased]", await TimelineTextAsync(waiting.Request.Owner), StringComparison.Ordinal);
        Assert.DoesNotContain("Erin Erase", await TimelineTextAsync(waiting.Request.Owner), StringComparison.Ordinal);

        var kept = await FindAsync(signed.Request.ItemId);
        Assert.Equal(("Erin Erase", "Erin Erase", email), (kept.Evidence.SignerName, kept.Evidence.TypedName, kept.Evidence.SignerEmail));
        Assert.Equal(AssentHashing.Sha256(kept.DocumentText), kept.Evidence.DocumentSha256);
        Assert.NotNull(kept.Evidence.Address);
        Assert.NotNull(kept.CertificateAttachmentId);

        var cleared = await FindAsync(waiting.Request.ItemId);
        Assert.Equal((SignatureRequestStatus.Revoked, "[erased]", null), (cleared.Status, cleared.Signer.Name, cleared.Signer.Email));
        Assert.True(cleared.IsErased());

        // Its page says that the text was erased, not that someone changed it.
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var page = await admin.GetStringAsync($"Admin/signatures/requests/{waiting.Request.ItemId}", TestContext.Current.CancellationToken);
        Assert.Contains("data-erased-document", page, StringComparison.Ordinal);
        Assert.DoesNotContain("data-signature-tampered", page, StringComparison.Ordinal);

        // The waiting link no longer signs, and another person's request is untouched.
        var late = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().SignAsync(waiting.Token, Typed("Erin Erase"), TestContext.Current.CancellationToken));
        Assert.Equal(SignatureLinkState.Revoked, late.LinkState);
        Assert.Equal("Olly Other", (await FindAsync(other.Request.ItemId)).Signer.Name);
    }

    [Fact]
    public async Task AnErasure_FindsAPersonByTheirRecord_AlsoWhenSomeoneElseSignsForThem()
    {
        // Arrange: a contact who signs without an address, and two documents someone else signs for them.
        const string Email = "robin.helper@example.com";
        var contact = new PartyRef(PartyKinds.Contact, "contact-by-record");
        var own = await CreateAsync(new RecordRef("TestRecord", "party-own"), "Nora Record", party: contact);
        var forThem = await CreateAsync(new RecordRef("TestRecord", "party-for-them"), "Robin Helper", Email, contact);
        var signed = await CreateAsync(new RecordRef("TestRecord", "party-signed"), "Robin Helper", Email, contact);
        var other = await CreateAsync(new RecordRef("TestRecord", "party-other"), "Nora Record", party: new PartyRef(PartyKinds.Contact, "another-contact"));
        await _site.InTenantAsync(services => SignInScopeAsync(services, signed.Token, "Robin Helper"));

        // Act
        var (exported, result) = await _site.InTenantAsync(async services =>
        {
            var personalData = services.GetRequiredService<IPersonalDataService>();

            return (await personalData.ExportAsync(Subject(), TestContext.Current.CancellationToken), await personalData.AnonymizeAsync(Subject(), "[erased]", TestContext.Current.CancellationToken));
        });

        // Assert: what someone else signed with isn't handed to the person.
        var records = exported.Records.Where(record => record.Kind == SignaturesConstants.RecordKind).ToList();
        var signedRecord = Assert.Single(records, record => record.Id == signed.Request.ItemId);
        Assert.Equal(3, records.Count);
        Assert.Equal("Robin Helper", signedRecord.Fields[nameof(AssentEvidence.SignerName)]);
        Assert.DoesNotContain(nameof(AssentEvidence.Address), signedRecord.Fields.Keys);
        Assert.DoesNotContain(nameof(SignatureSigner.Email), signedRecord.Fields.Keys);

        Assert.Equal(2, result.Records[SignaturesConstants.RecordKind]);
        Assert.True((await FindAsync(own.Request.ItemId)).IsErased());
        Assert.True((await FindAsync(forThem.Request.ItemId)).IsErased());
        Assert.Equal(SignatureRequestStatus.Signed, (await FindAsync(signed.Request.ItemId)).Status);
        Assert.Equal((SignatureRequestStatus.Pending, "Nora Record"), ((await FindAsync(other.Request.ItemId)).Status, (await FindAsync(other.Request.ItemId)).Signer.Name));
        Assert.DoesNotContain("Nora Record", await TimelineTextAsync(own.Request.Owner), StringComparison.Ordinal);
        Assert.Contains("Robin Helper", await TimelineTextAsync(forThem.Request.Owner), StringComparison.Ordinal);

        PersonalDataSubject Subject()
        {
            var subject = new PersonalDataSubject(phoneNumber: "+17025550188");
            subject.AddParty(contact);

            return subject;
        }
    }

    [Fact]
    public async Task AnErasure_OfAMemberNamedOnlyAsTheParty_ClearsTheirNameFromTheTimeline()
    {
        // Arrange: the request names neither an address nor a user, only the party.
        const string UserId = "member-party-only";
        var created = await CreateAsync(new RecordRef("TestRecord", "party-member"), "Mel Member", party: new PartyRef(PartyKinds.User, UserId));

        // Act
        await _site.InTenantAsync(services => services.GetRequiredService<IPersonalDataService>().AnonymizeAsync(new PersonalDataSubject(UserId), "[erased]", TestContext.Current.CancellationToken));

        // Assert
        Assert.True((await FindAsync(created.Request.ItemId)).IsErased());
        Assert.DoesNotContain("Mel Member", await TimelineTextAsync(created.Request.Owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnErasure_OfASignerNamedOnlyInTheEvidence_ClearsThem_AndDoesNotFail()
    {
        // Arrange: only the evidence of a request that no longer counts as signed says which user it was.
        const string UserId = "member-evidence-only";
        var created = await CreateAsync(new RecordRef("TestRecord", "evidence-only"), "Eve Evidence");
        await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SignatureRequestStore>();
            var request = await store.FindByIdAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
            request.Status = SignatureRequestStatus.Revoked;
            request.Evidence = new AssentEvidence { SignerName = "Eve Evidence", SignerUserId = UserId };
            await store.UpdateAsync(request, TestContext.Current.CancellationToken);
        });

        // Act
        await _site.InTenantAsync(services => services.GetRequiredService<IPersonalDataService>().AnonymizeAsync(new PersonalDataSubject(UserId), "[erased]", TestContext.Current.CancellationToken));

        // Assert
        Assert.DoesNotContain("Eve Evidence", await TimelineTextAsync(created.Request.Owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminPages_ListTheRequests_AndShowTheEvidence()
    {
        // Arrange
        var created = await CreateAsync(new RecordRef("TestRecord", "admin-pages"), "Ada Admin");
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);

        // Act
        var list = await admin.GetAsync("Admin/signatures/requests?Options.Status=Pending", TestContext.Current.CancellationToken);
        var details = await admin.GetAsync($"Admin/signatures/requests/{created.Request.ItemId}", TestContext.Current.CancellationToken);
        var settings = await admin.GetAsync("Admin/Settings/signatures", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("Ada Admin", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
    }

    [Fact]
    public async Task AWaiverSentAsALink_IsRecordedForThePersonItWasSentFor_WithItsEvidence()
    {
        // Arrange: a waiver, and the admin sends it as a link without an e-mail address.
        var documentId = await _site.InTenantAsync(async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Liability waiver",
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>I take part at my own risk.</p>", PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            return document.ItemId;
        });

        var party = new PartyRef(PartyKinds.Customer, "customer-" + documentId);
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var form = await admin.GetStringAsync($"Admin/waivers/{documentId}/request-signature", TestContext.Current.CancellationToken);

        // Act
        var sent = await admin.PostAsync($"Admin/waivers/{documentId}/request-signature", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["SignedFor"] = party.ToString(),
            ["Relationship"] = nameof(WaiverSignerRelationship.Self),
            ["SignerName"] = "Casey Customer",
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(form),
        }), TestContext.Current.CancellationToken);
        var sentPage = await sent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var signUrl = WebUtility.HtmlDecode(SignUrlRegex().Match(sentPage).Groups[1].Value);

        using var signer = await _site.CreateClientAsync();
        var (address, signPage) = await OpenAsync(signer, new Uri(signUrl).Segments[^1]);
        await PostSignAsync(signer, address, signPage, "Casey Customer");

        // Assert
        Assert.False(string.IsNullOrEmpty(signUrl), "The page did not show the signing link.");

        var signature = Assert.Single(await _site.InTenantAsync(services => services.GetRequiredService<WaiverSignatureStore>().ListForPartyAsync(party, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.Equal((documentId, 1, "Casey Customer", WaiverSignatureMethods.Typed), (signature.DocumentId, signature.VersionNumber, signature.SignedForName, signature.Method));
        Assert.Null(signature.SignerUserId);
        Assert.Equal(signature.Evidence?.SignatureRequestId, signature.ItemId);
        Assert.Equal(AssentHashing.Sha256("<p>I take part at my own risk.</p>"), signature.Evidence.DocumentSha256);

        using var details = await admin.GetAsync($"Admin/waivers/signatures/{signature.ItemId}", TestContext.Current.CancellationToken);
        Assert.Contains("data-waiver-evidence", await details.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWaiverChangedAfterItsLinkWasSent_IsSignedAsItWasSent()
    {
        // Arrange: a link sent for version 1; then version 2 is published and the waiver is turned off.
        const string sentText = "<p>I take part at my own risk.</p>";
        var party = new PartyRef(PartyKinds.Customer, "customer-" + Guid.NewGuid().ToString("n"));
        var (documentId, token) = await _site.InTenantAsync(async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Changed waiver",
                Versions = [new WaiverDocumentVersion { Number = 1, Body = sentText, PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            var result = await services.GetRequiredService<ISignatureRequestService>().CreateAsync(new SignatureRequestCreate
            {
                Owner = new RecordRef(WaiversConstants.DocumentRecordKind, document.ItemId),
                DocumentTitle = document.Name,
                DocumentVersion = "1",
                DocumentText = document.GetCurrentVersion().Body,
                DocumentIsHtml = true,
                Signer = new SignatureSigner { Name = "Vera Version" },
                Initialize = request => request.Put(new WaiverSigningLinkMetadata { DocumentId = document.ItemId, VersionNumber = 1, SignedFor = party, SignedForName = "Vera Version" }),
            }, TestContext.Current.CancellationToken);

            return (document.ItemId, result.Token);
        });

        await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<WaiverDocumentStore>();
            var document = await store.FindByIdAsync(documentId, TestContext.Current.CancellationToken);
            document.Versions.Add(new WaiverDocumentVersion { Number = 2, Body = "<p>I give up every claim.</p>", PublishedUtc = DateTime.UtcNow });
            document.IsActive = false;
            await store.UpdateAsync(document, TestContext.Current.CancellationToken);
        });

        using var client = await _site.CreateClientAsync();

        // Act
        var (address, page) = await OpenAsync(client, token);
        await PostSignAsync(client, address, page, "Vera Version");

        // Assert: the page, the hash and the signature are all of the text that was sent.
        var signature = Assert.Single(await _site.InTenantAsync(services => services.GetRequiredService<WaiverSignatureStore>().ListForPartyAsync(party, cancellationToken: TestContext.Current.CancellationToken)));
        Assert.Contains("I take part at my own risk.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("I give up every claim.", page, StringComparison.Ordinal);
        Assert.Equal(1, signature.VersionNumber);
        Assert.Equal(AssentHashing.Sha256(sentText), signature.Evidence.DocumentSha256);
    }

    [Fact]
    public async Task AWaiverSignatureFromBeforeTheEvidence_StillOpens()
    {
        // Arrange: a signature kept the way an earlier version kept it, with no evidence.
        var signatureId = await _site.InTenantAsync(async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Media consent",
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>Photos may be taken.</p>", PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            var signature = new WaiverSignature
            {
                ItemId = Guid.NewGuid().ToString("n"),
                DocumentId = document.ItemId,
                VersionNumber = 1,
                SignedFor = new PartyRef(PartyKinds.User, "legacy-user"),
                SignedForName = "Lee Legacy",
                SignerUserId = "legacy-user",
                SignerName = "Lee Legacy",
                Method = WaiverSignatureMethods.Typed,
                TypedSignature = "Lee Legacy",
                SignedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<WaiverSignatureStore>().CreateAsync(signature, TestContext.Current.CancellationToken);

            return signature.ItemId;
        });

        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);

        // Act
        using var details = await admin.GetAsync($"Admin/waivers/signatures/{signatureId}", TestContext.Current.CancellationToken);
        var html = await details.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Contains("Lee Legacy", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-waiver-evidence", html, StringComparison.Ordinal);
    }

    private Task<SignatureRequestResult> CreateAsync(RecordRef owner, string signerName, string email = null, PartyRef party = default)
        => _site.InTenantAsync(async services =>
        {
            var result = await services.GetRequiredService<ISignatureRequestService>().CreateAsync(new SignatureRequestCreate
            {
                Owner = owner,
                DocumentTitle = "Service agreement",
                DocumentVersion = "1",
                DocumentText = DocumentHtml,
                DocumentIsHtml = true,
                Signer = new SignatureSigner
                {
                    Name = signerName,
                    Email = email,
                    Party = party,
                },
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result;
        });

    private Task<SignatureRequest> FindAsync(string requestId)
        => _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().FindAsync(requestId, TestContext.Current.CancellationToken));

    private static async Task ExpireAsync(IServiceProvider services, string requestId)
    {
        var store = services.GetRequiredService<SignatureRequestStore>();
        var request = await store.FindByIdAsync(requestId, TestContext.Current.CancellationToken);
        request.ExpiresUtc = services.GetRequiredService<IClock>().UtcNow.AddMinutes(-1);
        await store.UpdateAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task SignInScopeAsync(IServiceProvider services, string token, string name)
    {
        var signed = await services.GetRequiredService<ISignatureRequestService>().SignAsync(token, Typed(name), TestContext.Current.CancellationToken);

        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));
    }

    private static SignatureSubmission Typed(string name)
        => new()
        {
            SignerName = name,
            Method = AssentMethod.Typed,
            TypedName = name,
            Agreed = true,
            RemoteAddress = "203.0.113.7",
            UserAgent = "SignaturesTests/1.0",
        };

    private Task<string> TimelineTextAsync(RecordRef owner)
        => _site.InTenantAsync(async services =>
        {
            var page = await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery { Subject = owner, IncludeInternal = true }, TestContext.Current.CancellationToken);

            return string.Join("\n", page.Entries.Select(entry => entry.Body));
        });

    // The record that owns the signed copy of a request.
    private static RecordRef CopiesOf(SignatureRequestResult created)
        => new(SignaturesConstants.RecordKind, created.Request.ItemId);

    // Opens a link the way a browser does: the link keeps its token in a cookie and redirects to the page. A link that
    // can't be read shows its page at once.
    private static async Task<(string Address, string Page)> OpenAsync(HttpClient client, string token)
    {
        using var opened = await client.GetAsync($"sign/{token}", TestContext.Current.CancellationToken);

        if (opened.StatusCode != HttpStatusCode.Redirect)
        {
            opened.EnsureSuccessStatusCode();

            return (null, await opened.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var address = opened.Headers.Location.ToString().TrimStart('/');

        return (address, await client.GetStringAsync(address, TestContext.Current.CancellationToken));
    }

    private static Task<HttpResponseMessage> PostSignAsync(HttpClient client, string address, string page, string name)
        => client.PostAsync(address, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["SignerName"] = name,
            ["Method"] = nameof(AssentMethod.Typed),
            ["TypedName"] = name,
            ["Agree"] = "true",
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), TestContext.Current.CancellationToken);

    [GeneratedRegex("value=\"([^\"]+)\"[^>]*data-waiver-sign-url")]
    private static partial Regex SignUrlRegex();
}
