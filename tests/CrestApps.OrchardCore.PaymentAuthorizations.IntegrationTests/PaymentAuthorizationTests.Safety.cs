using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Retention;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Indexes;
using OrchardCore.Notifications.Models;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// What happens when something goes wrong or someone other than the payer is involved: a retry in a later period, a
/// withdrawal that can't close its link, a link staff saw, a signature given for the payer, an erasure.
/// </summary>
public sealed partial class PaymentAuthorizationTests
{
    [Fact]
    public async Task TheRecordCovered_IsNamedByTheSite_NotByWhoAsks()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var covered = await RequestAsync(payer);
        var source = new RecordRef(PaymentAuthorizationsConstants.RecordKind, covered.Authorization.ItemId);

        // Act
        var requested = await RequestAsync(payer, change: create =>
        {
            create.Scope.SourceScope = PaymentAuthorizationSourceScope.Record;
            create.Scope.Source = source;
            create.Scope.SourceName = "a small invoice";
            create.Scope.SourceDescription = "one small invoice";
        });
        var authorization = await FindAsync(requested);

        // Assert
        Assert.DoesNotContain("a small invoice", authorization.Text, StringComparison.Ordinal);
        Assert.Contains(NameOf(payer), authorization.Scope.SourceName, StringComparison.Ordinal);
        Assert.Contains($"Covers: Only this record: {authorization.Scope.SourceName}\n", authorization.Text, StringComparison.Ordinal);
        Assert.Contains($"Reference of the record: {source}\n", authorization.Text, StringComparison.Ordinal);
        Assert.Contains("Description of the payments: one small invoice\n", authorization.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("the signer")]
    [InlineData("the description")]
    [InlineData("the reference")]
    public async Task AnAccountNumber_IsRefused_AndNeverRepeated(string where)
    {
        // Arrange
        const string Number = "123456789012";
        var payer = await CreatePayerAsync();
        var create = new PaymentAuthorizationCreate
        {
            Payer = payer,
            PayerName = "Contoso",
            Rail = PaymentAuthorizationsConstants.Rails.Card,
            MethodReference = where == "the reference" ? "acct" + Number : Method,
            MethodLabel = "Contoso Card",
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = PaymentAuthorizationSourceScope.Any,
                SourceDescription = where == "the description" ? "from account " + Number : "invoices",
                MaxAmount = 100,
                Currency = "USD",
                Frequency = PaymentAuthorizationFrequency.Once,
            },
            SignerName = where == "the signer" ? "Pat " + Number : "Pat Payer",
            SignerUserId = payer.Id,
        };

        // Act
        var result = await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RequestAsync(create, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(result.Succeeded);
        Assert.DoesNotContain(Number, Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARetryInALaterPeriod_TakesAChargeOfThatPeriod_OrIsRefused()
    {
        // Arrange: two authorizations with one charge a year, each used last year.
        var payer = await CreatePayerAsync();
        var full = await CreatePayerAsync();
        await SignAsync(await RequestAsync(payer));
        await SignAsync(await RequestAsync(full));
        var first = await ReserveAsync(payer, 50, $"{payer.Id}-key");
        var second = await ReserveAsync(full, 50, $"{full.Id}-key");
        await MoveToLastYearAsync(first);
        await MoveToLastYearAsync(second);
        Assert.True((await ReserveAsync(full, 50, $"{full.Id}-this-year")).Succeeded);

        // Act
        var retried = await ReserveAsync(payer, 50, $"{payer.Id}-key");
        var another = await ReserveAsync(payer, 50, $"{payer.Id}-another");
        var refused = await ReserveAsync(full, 50, $"{full.Id}-key");

        // Assert
        Assert.True(retried.Succeeded);
        Assert.Equal((first.Use.ItemId, first.Use.Day), (retried.Use.ItemId, retried.Use.Day));
        Assert.False(another.Succeeded);
        Assert.False(refused.Succeeded);
    }

    [Fact]
    public async Task AWithdrawalThatCantCloseTheLink_Fails_AndCanBeTriedAgain()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        var id = requested.Authorization.ItemId;

        // Act
        _site.Faults.RevokeFailsFor = requested.Authorization.SignatureRequestId;
        PaymentAuthorizationResult failed;

        try
        {
            failed = await RevokeAsync(id, payer.Id);
        }
        finally
        {
            _site.Faults.RevokeFailsFor = null;
        }

        var waiting = await FindAsync(requested);
        var withdrawn = await RevokeAsync(id, payer.Id);
        var ended = await FindAsync(requested);

        // Assert
        Assert.False(failed.Succeeded);
        Assert.False(failed.Changed);
        Assert.Equal(PaymentAuthorizationStatus.Pending, waiting.Status);
        Assert.True(withdrawn.Changed);
        Assert.Equal((PaymentAuthorizationStatus.Cancelled, payer.Id, true), (ended.Status, ended.RevokedByUserId, ended.RevokedByPayer));
        Assert.Equal(SignatureRequestStatus.Revoked, (await FindSignatureAsync(requested)).Status);
    }

    [Fact]
    public async Task WithdrawingOneThatWasJustSigned_RevokesTheGrant()
    {
        // Arrange: signed, but the authorization wasn't told yet.
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);
        await ChangeAsync(requested.Authorization.ItemId, authorization =>
        {
            authorization.Status = PaymentAuthorizationStatus.Pending;
            authorization.GrantedUtc = null;
        });

        // Act
        var revoked = await RevokeAsync(requested.Authorization.ItemId, payer.Id);
        var ended = await FindAsync(requested);

        // Assert
        Assert.True(revoked.Changed);
        Assert.Equal(PaymentAuthorizationStatus.Revoked, ended.Status);
        Assert.NotNull(ended.GrantedUtc);
    }

    [Fact]
    public async Task TheUpkeep_GoesOnAfterOneThatFails()
    {
        // Arrange: two were signed without the authorization being told, and the older one can't be read.
        var broken = await CreateSignedButWaitingAsync(daysAgo: 3);
        var fine = await CreateSignedButWaitingAsync(daysAgo: 2);

        // Act
        _site.Faults.FindFailsFor = broken.Authorization.SignatureRequestId;

        try
        {
            await RunMaintenanceAsync();
        }
        finally
        {
            _site.Faults.FindFailsFor = null;
        }

        var stillWaiting = (await FindAsync(broken)).Status;
        var granted = (await FindAsync(fine)).Status;
        await RunMaintenanceAsync();

        // Assert
        Assert.Equal(PaymentAuthorizationStatus.Pending, stillWaiting);
        Assert.Equal(PaymentAuthorizationStatus.Active, granted);
        Assert.Equal(PaymentAuthorizationStatus.Active, (await FindAsync(broken)).Status);
    }

    [Fact]
    public async Task SignatureStaff_NeedThePermissionOfAuthorizations_AndALinkTheySeeIsWrittenDown()
    {
        // Arrange: someone who manages signature requests and sees authorizations, but doesn't manage them.
        var name = "staff" + Guid.NewGuid().ToString("n")[..12];
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = "Roles",
            ["Roles"] = new JsonArray(new JsonObject
            {
                ["Name"] = "SignatureStaff",
                ["Description"] = "Manages signature requests",
                ["PermissionBehavior"] = "Add",
                ["Permissions"] = new JsonArray("AccessAdminPanel", "ManageSignatureRequests", "ViewPaymentAuthorizations"),
            }),
        });
        await _site.InTenantAsync(services => OrchardTestHost.CreateUserAsync(services, name, "SignatureStaff"));

        // No e-mail address, so a new link is shown instead of sent.
        var requested = await RequestAsync(await CreatePayerAsync(), change: create => create.SignerEmail = null);
        var address = $"Admin/signatures/requests/{requested.Authorization.SignatureRequestId}";
        var cancellationToken = TestContext.Current.CancellationToken;
        using var staff = await _site.CreateClientAsync(name);
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var before = await FindSignatureAsync(requested);

        // Act
        var staffPage = await staff.GetStringAsync(address, cancellationToken);
        var staffToken = OrchardTestHost.AntiforgeryToken(await staff.GetStringAsync("ChangePassword", cancellationToken));
        using var staffRevoke = await PostAsync(staff, $"{address}/revoke", staffToken);
        using var staffLink = await PostAsync(staff, $"{address}/new-link", staffToken);
        var untouched = await FindSignatureAsync(requested);

        var adminPage = await admin.GetStringAsync(address, cancellationToken);
        using var adminLink = await PostAsync(admin, $"{address}/new-link", OrchardTestHost.AntiforgeryToken(adminPage));
        var renewed = await FindSignatureAsync(requested);
        var seen = await FindAsync(requested);
        var details = await admin.GetStringAsync($"Admin/payment-authorizations/{seen.ItemId}", cancellationToken);

        // Assert
        Assert.DoesNotContain("/new-link", staffPage, StringComparison.Ordinal);
        Assert.False(staffRevoke.IsSuccessStatusCode);
        Assert.False(staffLink.IsSuccessStatusCode);
        Assert.Equal((SignatureRequestStatus.Pending, before.LinkNonce), (untouched.Status, untouched.LinkNonce));

        Assert.Contains("/new-link", adminPage, StringComparison.Ordinal);
        Assert.NotEqual(before.LinkNonce, renewed.LinkNonce);
        Assert.False(string.IsNullOrEmpty(Assert.Single(seen.LinkViews).UserId));
        Assert.Contains("data-payment-authorization-link-shown", details, StringComparison.Ordinal);
        Assert.Contains("See the signature request", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkThatCannotBeWrittenDown_IsNotShown_AndStaffAreAskedToTryAgain()
    {
        // Arrange
        var requested = await RequestAsync(await CreatePayerAsync(), change: create => create.SignerEmail = null);
        var address = $"Admin/signatures/requests/{requested.Authorization.SignatureRequestId}";
        var cancellationToken = TestContext.Current.CancellationToken;
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var token = OrchardTestHost.AntiforgeryToken(await admin.GetStringAsync(address, cancellationToken));
        _site.Faults.LinkShownFailsFor = requested.Authorization.SignatureRequestId;

        // Act
        using var failed = await PostAsync(admin, $"{address}/new-link", token);
        var page = await admin.GetStringAsync(address, cancellationToken);
        _site.Faults.LinkShownFailsFor = null;
        using var renewed = await PostAsync(admin, $"{address}/new-link", token);

        // Assert: no error page, no link, and the next try works.
        Assert.Equal(HttpStatusCode.Redirect, failed.StatusCode);
        Assert.Contains("shown right now. Make a new link in a moment.", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Single((await FindAsync(requested)).LinkViews);
    }

    [Fact]
    public async Task ANumberInThePayersNameOrTheRecordsTitle_IsMaskedInTheSignedText()
    {
        // Arrange: a record whose title holds an account number, and a payer whose name holds a card number.
        var payer = await CreatePayerAsync();
        var covered = await RequestAsync(payer);
        await ChangeAsync(covered.Authorization.ItemId, authorization => authorization.PayerName = "Fabrikam 000123456789");

        // Act
        var requested = await RequestAsync(payer, change: create =>
        {
            create.PayerName = "Nora 4242.4242.4242.4242";
            create.Scope.SourceScope = PaymentAuthorizationSourceScope.Record;
            create.Scope.Source = new RecordRef(PaymentAuthorizationsConstants.RecordKind, covered.Authorization.ItemId);
            create.Scope.SourceDescription = "calls to 702-555-0100";
        });
        var authorization = await FindAsync(requested);

        // Assert: only the last four digits are left, and a phone number in the description stays.
        Assert.Equal("Nora ****.****.****.4242", authorization.PayerName);
        Assert.Contains("Fabrikam ********6789", authorization.Scope.SourceName, StringComparison.Ordinal);
        Assert.Contains("Fabrikam ********6789", authorization.Text, StringComparison.Ordinal);
        Assert.Contains("Nora ****.****.****.4242", authorization.Text, StringComparison.Ordinal);
        Assert.Contains("702-555-0100", authorization.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("000123456789", authorization.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("4242.4242", authorization.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADateRangeOrARecordNumber_StaysInTheSignedText()
    {
        // Arrange: a record whose title holds both.
        const string Title = "INV-20261222-0001, support 2026-01-01 - 2026-12-31";
        var payer = await CreatePayerAsync();
        var covered = await RequestAsync(payer);
        await ChangeAsync(covered.Authorization.ItemId, authorization => authorization.PayerName = Title);

        // Act
        var requested = await RequestAsync(payer, change: create =>
        {
            create.Scope.SourceScope = PaymentAuthorizationSourceScope.Record;
            create.Scope.Source = new RecordRef(PaymentAuthorizationsConstants.RecordKind, covered.Authorization.ItemId);
            create.Scope.SourceDescription = "support 2026-01-01 - 2026-12-31";
        });
        var authorization = await FindAsync(requested);

        // Assert
        Assert.Contains(Title, authorization.Scope.SourceName, StringComparison.Ordinal);
        Assert.Contains(Title, authorization.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACardNumberInAReasonToDecline_IsMaskedOnTheRequestAndTheTimeline()
    {
        // Arrange
        var requested = await RequestAsync(await CreatePayerAsync());
        var token = await CreateTokenAsync(requested);

        // Act
        var answer = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().DeclineAsync(token, "Since 2026-12-31 use 4242 4242 4242 4242 or call 702-555-0100", Typed("Pat Payer"), TestContext.Current.CancellationToken));
        var signature = await FindSignatureAsync(requested);
        var entries = await ListTimelineAsync(requested);

        // Assert
        Assert.True(answer.Succeeded, string.Join(" ", answer.Errors));
        Assert.Equal("Since 2026-12-31 use **** **** **** 4242 or call 702-555-0100", signature.DeclineReason);
        Assert.Contains(entries, entry => entry.Body.Contains("**** **** **** 4242", StringComparison.Ordinal));
        Assert.DoesNotContain(entries, entry => entry.Body.Contains("4242 4242", StringComparison.Ordinal));
        Assert.DoesNotContain("4242 4242", (await FindAsync(requested)).EndReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignerAskedWithoutAnAddress_GetsTheirCopyAtTheAddressOfTheirAccount()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer, change: create => create.SignerEmail = null);

        // Act
        await SignAsync(requested);
        var copy = Assert.Single(await ListEmailsAsync(requested.Authorization.ItemId));

        // Assert
        Assert.Equal((PaymentAuthorizationsConstants.EmailKinds.Copy, NameOf(payer) + "@example.com"), (copy.Kind, copy.To));
    }

    [Fact]
    public async Task WhenSomeoneElseSigns_ThePayerIsTold_AndOnlyWhoCanOpenThePageGetsALink()
    {
        // Arrange: the signer has no account; the payer does.
        const string Outsider = "outsider@example.com";
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer, change: create =>
        {
            create.SignerName = "Robin Outsider";
            create.SignerEmail = Outsider;
            create.SignerUserId = null;
        });
        var id = requested.Authorization.ItemId;

        // The site's address makes links possible; the first page builds its routes.
        using var client = await _site.CreateClientAsync(NameOf(payer));
        await client.GetStringAsync("payment-authorizations", TestContext.Current.CancellationToken);
        await SetBaseUrlAsync("https://contoso.example");

        // Act
        try
        {
            await SignAsync(requested, "Robin Outsider");
        }
        finally
        {
            await SetBaseUrlAsync(null);
        }

        var emails = await ListEmailsAsync(id);
        var copy = Assert.Single(emails, email => email.Kind == PaymentAuthorizationsConstants.EmailKinds.Copy);
        var told = Assert.Single(emails, email => email.Kind == PaymentAuthorizationsConstants.EmailKinds.PayerCopy);

        // Assert
        Assert.Equal(Outsider, copy.To);
        Assert.DoesNotContain($"payment-authorizations/{id}", copy.Text, StringComparison.Ordinal);
        Assert.Contains("To revoke it, contact", copy.Text, StringComparison.Ordinal);
        Assert.Equal(NameOf(payer) + "@example.com", told.To);
        Assert.Contains("Robin Outsider signed a payment authorization", told.Text, StringComparison.Ordinal);
        Assert.Contains("tell ", told.Text, StringComparison.Ordinal);

        // The payer has an account, so they are notified too: what to do and where, without the text that was signed.
        var notice = Assert.Single(await ListNotificationsAsync(payer)).GetOrCreate<NotificationBodyInfo>().TextBody;
        Assert.StartsWith("Robin Outsider signed a payment authorization", notice, StringComparison.Ordinal);
        Assert.Contains("right away", notice, StringComparison.Ordinal);
        Assert.EndsWith($"payment-authorizations/{id}", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("authorizes", notice, StringComparison.Ordinal);
        Assert.Contains($"https://contoso.example/payment-authorizations/{id}", told.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APayerWhoseNameNoFontCanWrite_SignsAndGetsTheText_AndThePagesSayThereIsNoPdf()
    {
        // Arrange: a name that runs from right to left, which no PDF is made of.
        const string Name = "\u05D3\u05E0\u05D4 \u05DB\u05D4\u05DF";
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer, change: create =>
        {
            create.PayerName = Name;
            create.SignerName = Name;
        });
        var id = requested.Authorization.ItemId;
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await _site.CreateClientAsync(NameOf(payer));
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);

        // Act
        await SignAsync(requested, Name);
        var granted = await FindAsync(requested);
        var signature = await FindSignatureAsync(requested);
        var page = await client.GetStringAsync($"payment-authorizations/{id}", cancellationToken);
        using var download = await client.GetAsync($"payment-authorizations/{id}/signed-copy", cancellationToken);
        var details = await admin.GetStringAsync($"Admin/payment-authorizations/{id}", cancellationToken);
        using var adminDownload = await admin.GetAsync($"Admin/payment-authorizations/{id}/signed-copy", cancellationToken);
        var copy = Assert.Single(await ListEmailsAsync(id));

        // Assert: it is granted, and neither page offers a copy that was never made.
        Assert.Equal((PaymentAuthorizationStatus.Active, Name), (granted.Status, granted.SignerName));
        Assert.False(signature.HasSignedCopy());
        Assert.Contains("data-payment-authorization-no-copy", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/signed-copy", page, StringComparison.Ordinal);
        Assert.Contains("data-payment-authorization-no-copy=\"UnsupportedText\"", details, StringComparison.Ordinal);
        Assert.DoesNotContain("/signed-copy", details, StringComparison.Ordinal);

        // An old link goes back to the page with a message.
        Assert.Equal(HttpStatusCode.Redirect, download.StatusCode);
        Assert.EndsWith($"payment-authorizations/{id}", download.Headers.Location?.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, adminDownload.StatusCode);

        // The copy that is sent holds the text itself.
        Assert.Contains(granted.Text, copy.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErasingTheSigner_ClosesTheirLink_AndLeavesTheNameOfAnotherPayer()
    {
        // Arrange: one person signs for another payer; another asks for an authorization of their own; one is granted.
        const string Signer = "robin.erased@example.com";
        var payer = await CreatePayerAsync();
        var signedForOther = await RequestAsync(payer, change: create =>
        {
            create.SignerName = "Robin Erased";
            create.SignerEmail = Signer;
            create.SignerUserId = null;
        });
        var token = await CreateTokenAsync(signedForOther);
        var own = await RequestAsync(await CreatePayerAsync());
        var granted = await RequestAsync(own.Authorization.Payer);
        await SignAsync(granted);

        // Act
        await EraseAsync(new PersonalDataSubject(email: Signer));
        await EraseAsync(new PersonalDataSubject(userId: own.Authorization.Payer.Id));
        var opened = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().SignAsync(token, Typed("Robin Erased"), TestContext.Current.CancellationToken));
        var other = await FindAsync(signedForOther);
        var erased = await FindAsync(own);

        // Assert
        Assert.False(opened.Succeeded);
        Assert.Equal((PaymentAuthorizationStatus.Cancelled, NameOf(payer)), (other.Status, other.PayerName));
        Assert.Equal(("(erased)", null, null), (other.SignerName, other.SignerEmail, other.Text));
        Assert.Null(await FindSignatureAsync(signedForOther));
        Assert.Empty(await ListTimelineAsync(signedForOther));

        Assert.Equal((PaymentAuthorizationStatus.Cancelled, "(erased)", "(erased)"), (erased.Status, erased.PayerName, erased.SignerName));
        Assert.Equal((PaymentAuthorizationStatus.Active, NameOf(own.Authorization.Payer)), ((await FindAsync(granted)).Status, (await FindAsync(granted)).PayerName));
    }

    [Fact]
    public async Task ErasingASignerOfSeveral_LeavesOneDocumentOfEach_WithoutThePerson()
    {
        // Arrange: one that waits, which the erasure withdraws and saves, then one declined and one withdrawn.
        const string Name = "Nora Thrice";
        const string Email = "nora.thrice@example.com";
        var payer = await CreatePayerAsync();
        var waiting = await RequestAsync(payer, change: Signer);
        var declined = await RequestAsync(payer, change: Signer);
        var withdrawn = await RequestAsync(payer, change: Signer);
        var token = await CreateTokenAsync(declined);
        var answer = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().DeclineAsync(token, "Nora Thrice says no", Typed(Name), TestContext.Current.CancellationToken));
        Assert.True(answer.Succeeded, string.Join(" ", answer.Errors));
        Assert.True((await RevokeAsync(withdrawn.Authorization.ItemId, payer.Id)).Changed);

        // Act
        await EraseAsync(new PersonalDataSubject(email: Email));

        // Assert
        foreach (var requested in new[] { waiting, declined, withdrawn })
        {
            var documents = await ListDocumentsAsync(requested.Authorization.ItemId);

            // A second document with the same id would leave everything in the first.
            var erased = Assert.Single(documents);
            var json = JsonSerializer.Serialize(erased);

            Assert.Equal(PaymentAuthorizationStatus.Cancelled, erased.Status);
            Assert.Equal(("(erased)", null, null, null, null), (erased.SignerName, erased.SignerEmail, erased.MethodLabel, erased.Last4, erased.Text));
            Assert.DoesNotContain(Name, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Email, json, StringComparison.OrdinalIgnoreCase);
            Assert.Null(await FindSignatureAsync(requested));
            Assert.Empty(await ListTimelineAsync(requested));
        }

        static void Signer(PaymentAuthorizationCreate create)
        {
            create.SignerName = Name;
            create.SignerEmail = Email;
            create.SignerUserId = null;
        }
    }

    [Fact]
    public async Task AnErasure_SavesNothingItself_SoItsCallerKeepsOneDocumentAndCanTakeItBack()
    {
        // Arrange: the caller holds a record of its own, as the erasure of a customer holds the customer.
        const string Email = "sam.waiting@example.com";
        var held = await RequestAsync(await CreatePayerAsync());
        var waiting = await RequestAsync(await CreatePayerAsync(), change: create =>
        {
            create.SignerName = "Sam Waiting";
            create.SignerEmail = Email;
            create.SignerUserId = null;
        });

        // Act: once the caller gives up, once it goes on and saves its own record.
        await _site.InTenantAsync(async services =>
        {
            await EraseInAsync(services, new PersonalDataSubject(email: Email));
            await services.GetRequiredService<ISession>().CancelAsync();
        });
        var (kept, keptSignature) = (await FindAsync(waiting), await FindSignatureAsync(waiting));

        await _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<PaymentAuthorizationStore>();
            var record = await store.FindByIdAsync(held.Authorization.ItemId, TestContext.Current.CancellationToken);
            await EraseInAsync(services, new PersonalDataSubject(email: Email));
            record.MethodLabel = "Changed by the caller";
            await store.UpdateAsync(record, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Equal((PaymentAuthorizationStatus.Pending, "Sam Waiting"), (kept.Status, kept.SignerName));
        Assert.Equal(SignatureRequestStatus.Pending, keptSignature?.Status);
        Assert.Equal("Changed by the caller", Assert.Single(await ListDocumentsAsync(held.Authorization.ItemId)).MethodLabel);
        Assert.Equal((PaymentAuthorizationStatus.Cancelled, "(erased)"), ((await FindAsync(waiting)).Status, (await FindAsync(waiting)).SignerName));
        Assert.Null(await FindSignatureAsync(waiting));
    }

    [Fact]
    public async Task AnErasure_KeepsWhatWasSignedAMomentAgo()
    {
        // Arrange: signed, and not granted yet.
        var signed = await CreateSignedButWaitingAsync(daysAgo: 0);

        // Act
        await EraseAsync(new PersonalDataSubject(userId: signed.Authorization.Payer.Id));

        // Assert: it is evidence, and what grants it later still finds it.
        Assert.Equal(PaymentAuthorizationStatus.Pending, (await FindAsync(signed)).Status);
        Assert.Equal("Pat Payer", (await FindAsync(signed)).SignerName);
        Assert.Equal(SignatureRequestStatus.Signed, (await FindSignatureAsync(signed))?.Status);
    }

    [Fact]
    public async Task ErasingASigner_AlsoRemovesTheirNameAsThePayer_ButNotTheNameOfAnAccount()
    {
        // Arrange: a contact who signs for themself, one who pays with someone else, and an account they sign for.
        const string Name = "Nora Contact";
        const string Email = "nora.contact@example.com";
        var user = await CreatePayerAsync();
        var own = await RequestAsync(user, change: create => Set(create, PartyKinds.Contact, "NORA CONTACT"));
        var shared = await RequestAsync(user, change: create => Set(create, PartyKinds.Contact, "Nora Contact-Smith, nora.contact@example.com"));
        var account = await RequestAsync(user, change: create => Set(create, PartyKinds.Account, "Contoso Supply"));

        // Act
        await EraseAsync(new PersonalDataSubject(email: Email));

        // Assert
        Assert.Equal("(erased)", (await FindAsync(own)).PayerName);
        Assert.DoesNotContain(Email, (await FindAsync(shared)).PayerName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("Contoso Supply", "(erased)"), ((await FindAsync(account)).PayerName, (await FindAsync(account)).SignerName));

        static void Set(PaymentAuthorizationCreate create, string kind, string payerName)
        {
            create.Payer = new PartyRef(kind, Guid.NewGuid().ToString("n")[..26]);
            create.PayerName = payerName;
            create.SignerName = Name;
            create.SignerEmail = Email;
            create.SignerUserId = null;
        }
    }

    [Theory]
    [InlineData(PartyKinds.Contact)]
    [InlineData(PartyKinds.Customer)]
    public async Task ErasingAPayerSomeoneElseSignsFor_FindsThemByTheirRecord_AndKeepsTheSigner(string kind)
    {
        // Arrange: nothing on the authorization says who the person is but the record that pays.
        const string Name = "Nora Record";
        var party = new PartyRef(kind, Guid.NewGuid().ToString("n")[..26]);
        var user = await CreatePayerAsync();
        var waiting = await RequestAsync(user, change: create => Set(create, party));
        var granted = await RequestAsync(user, change: create => Set(create, party));
        var other = await RequestAsync(user, change: create => Set(create, new PartyRef(kind, Guid.NewGuid().ToString("n")[..26])));
        await SignAsync(granted, "Robin Helper");
        var subject = new PersonalDataSubject(phoneNumber: "+17025550188");
        subject.AddName(Name);
        subject.AddParty(party);
        var export = new PersonalDataExport();

        // Act
        await _site.InTenantAsync(services => services.GetServices<IPersonalDataContributor>()
            .Single(contributor => contributor.GetType().Name == "PaymentAuthorizationPersonalDataContributor")
            .ExportAsync(new PersonalDataExportContext(subject, export), TestContext.Current.CancellationToken));
        await EraseAsync(subject);

        // Assert: the export has both without the address of the person who signs.
        Assert.Equal(
            new[] { waiting.Authorization.ItemId, granted.Authorization.ItemId }.Order(StringComparer.Ordinal),
            export.Records.Select(record => record.Id).Order(StringComparer.Ordinal));
        Assert.All(export.Records, record => Assert.Null(record.Fields[nameof(PaymentAuthorization.SignerEmail)]));

        var erased = await FindAsync(waiting);
        Assert.Equal((PaymentAuthorizationStatus.Cancelled, "(erased)", "Robin Helper", null), (erased.Status, erased.PayerName, erased.SignerName, erased.Text));
        Assert.Null(await FindSignatureAsync(waiting));
        Assert.Empty(await ListTimelineAsync(waiting));
        Assert.Equal((PaymentAuthorizationStatus.Active, Name), ((await FindAsync(granted)).Status, (await FindAsync(granted)).PayerName));
        Assert.Equal((PaymentAuthorizationStatus.Pending, Name), ((await FindAsync(other)).Status, (await FindAsync(other)).PayerName));

        static void Set(PaymentAuthorizationCreate create, PartyRef payer)
        {
            create.Payer = payer;
            create.PayerName = Name;
            create.SignerName = "Robin Helper";
            create.SignerEmail = "robin.helper@example.com";
            create.SignerUserId = null;
        }
    }

    [Fact]
    public async Task ErasingAContactWhoSignsWithAnUnknownAddress_RemovesThemAsThePayerAndTheSigner_AlsoWhenDoneTwice()
    {
        // Arrange: the request for erasure knows the contact, but not the address they sign with.
        const string Name = "Nell Nomail";
        var contact = new PartyRef(PartyKinds.Contact, Guid.NewGuid().ToString("n")[..26]);
        var requested = await RequestAsync(await CreatePayerAsync(), change: create =>
        {
            create.Payer = contact;
            create.PayerName = Name;
            create.SignerName = Name;
            create.SignerEmail = "nell.nomail@example.com";
            create.SignerUserId = null;
            create.Scope.SourceDescription = "The yearly plan of Nell Nomail";
        });
        var subject = new PersonalDataSubject(phoneNumber: "+17025550189");
        subject.AddParty(contact);

        // Act: the first erasure removes the address, which the second one then can't go by.
        await EraseAsync(subject);
        await EraseAsync(subject);

        // Assert
        var erased = await FindAsync(requested);
        Assert.Equal(("(erased)", "(erased)", null), (erased.PayerName, erased.SignerName, erased.SignerEmail));
        Assert.DoesNotContain(Name, erased.Scope.SourceDescription, StringComparison.Ordinal);
        Assert.Null(await FindSignatureAsync(requested));
    }

    [Fact]
    public async Task ANotificationThatFails_NeitherHoldsBackTheEMails_NorSendsThemTwice()
    {
        // Arrange: the payer, who is told after the signer, can't be notified.
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer, change: create =>
        {
            create.SignerName = "Robin Outsider";
            create.SignerEmail = "outsider@example.com";
            create.SignerUserId = null;
        });
        _site.NotificationFaults.FailsFor = payer.Id;

        // Act: signing tells the observers, and running the queue again would tell those that failed.
        try
        {
            await SignAsync(requested, "Robin Outsider");
            await _site.InTenantAsync(services => MakeWorkDueAsync(services.GetRequiredService<ISession>(), requested.Authorization.ItemId));
            await _site.InTenantAsync(services => services.GetRequiredService<LeasedWorkRunner<PaymentAuthorizationWork>>().RunDueAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            _site.NotificationFaults.FailsFor = null;
        }

        // Assert
        Assert.Equal(
            [PaymentAuthorizationsConstants.EmailKinds.Copy, PaymentAuthorizationsConstants.EmailKinds.PayerCopy],
            (await ListEmailsAsync(requested.Authorization.ItemId)).Select(email => email.Kind).Order(StringComparer.Ordinal));
        Assert.Empty(await ListNotificationsAsync(payer));
    }

    [Fact]
    public async Task ANotification_HasAnotherSubjectThanTheEMail()
    {
        // Arrange: whoever gets notifications by e-mail gets both.
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);

        // Act
        await SignAsync(requested);
        await RevokeAsync(requested.Authorization.ItemId, payer.Id);

        // Assert
        var title = (await FindAsync(requested)).TextTitle;
        Assert.Equal(
            [$"No longer in force: {title}", $"You signed: {title}"],
            (await ListNotificationsAsync(payer)).Select(notification => notification.Subject).Order(StringComparer.Ordinal));
        Assert.Equal(
            [$"Revoked: {title}", $"Your copy: {title}"],
            (await ListEmailsAsync(requested.Authorization.ItemId)).Select(email => email.Subject).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheSubjectsForThePayersContacts_LeaveOutTheNameTheSignerTyped()
    {
        // Arrange: whoever has the link types any name.
        const string Typed = "Your account is locked, call Robin";
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer, change: create =>
        {
            create.SignerName = Typed;
            create.SignerEmail = "robin." + NameOf(payer) + "@example.com";
            create.SignerUserId = null;
        });

        // Act
        await SignAsync(requested, Typed);

        // Assert
        var authorization = await FindAsync(requested);
        var email = Assert.Single(await ListEmailsAsync(requested.Authorization.ItemId), email => email.Kind == PaymentAuthorizationsConstants.EmailKinds.PayerCopy);
        Assert.Equal(Typed, authorization.SignerName);
        Assert.Equal($"Authorization signed for {NameOf(payer)}", Assert.Single(await ListNotificationsAsync(payer)).Subject);
        Assert.Equal($"Signed for {NameOf(payer)}: {authorization.TextTitle}", email.Subject);
    }

    [Theory]
    [InlineData(TemplatedEmailOutboxStatus.Sent, true)]
    [InlineData(TemplatedEmailOutboxStatus.Queued, false)]
    [InlineData(TemplatedEmailOutboxStatus.Skipped, false)]
    public async Task TheNotificationOfTheSigner_PromisesACopy_OnlyWhenItWasSent(TemplatedEmailOutboxStatus status, bool isPromised)
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        _site.EmailAnswers.Statuses[requested.Authorization.ItemId] = status;

        // Act
        await SignAsync(requested);
        var notice = Assert.Single(await ListNotificationsAsync(payer)).GetOrCreate<NotificationBodyInfo>().TextBody;

        // Assert
        Assert.StartsWith($"You signed a payment authorization for {NameOf(payer)}.", notice, StringComparison.Ordinal);
        Assert.Equal(isPromised, notice.Contains("Your copy comes by e-mail.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AReasonToRevoke_IsCutToItsLength_AndAPageAcceptsNoneOfAnyLength()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);
        var id = requested.Authorization.ItemId;
        var tooLong = new string('a', 40_000);
        using var client = await _site.CreateClientAsync(NameOf(payer));
        using var admin = await _site.CreateClientAsync(TestSiteLogin.UserName);
        var token = OrchardTestHost.AntiforgeryToken(await client.GetStringAsync($"payment-authorizations/{id}", TestContext.Current.CancellationToken));
        var adminToken = OrchardTestHost.AntiforgeryToken(await admin.GetStringAsync($"Admin/payment-authorizations/{id}", TestContext.Current.CancellationToken));

        // Act
        using var refused = await PostAsync(client, $"payment-authorizations/{id}/revoke", token, ("Confirm", "true"), ("Reason", tooLong));
        using var adminRefused = await PostAsync(admin, $"Admin/payment-authorizations/{id}/revoke", adminToken, ("reason", tooLong));
        var untouched = await FindAsync(requested);

        using var revoked = await PostAsync(client, $"payment-authorizations/{id}/revoke", token, ("Confirm", "true"), ("Reason", new string('a', 489) + " 4242 4242 4242 4242 " + new string('b', 20_000)));
        var ended = await FindAsync(requested);

        // Assert: a number at the cut is masked as a whole, and no space is left at the end.
        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (refused.StatusCode, adminRefused.StatusCode));
        Assert.Equal(PaymentAuthorizationStatus.Active, untouched.Status);
        Assert.Equal(HttpStatusCode.Redirect, revoked.StatusCode);
        Assert.Equal((PaymentAuthorizationStatus.Revoked, new string('a', 489) + " **** ****"), (ended.Status, ended.EndReason));
    }

    private static async Task MakeWorkDueAsync(ISession session, string authorizationId)
    {
        foreach (var work in await session.Query<PaymentAuthorizationWork>(collection: PaymentAuthorizationWork.CollectionName).ListAsync(TestContext.Current.CancellationToken))
        {
            if (work.AuthorizationId == authorizationId)
            {
                work.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);
                await session.SaveAsync(work, collection: PaymentAuthorizationWork.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            }
        }
    }

    private Task<Notification[]> ListNotificationsAsync(PartyRef user)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<ISession>()
            .Query<Notification, NotificationIndex>(index => index.UserId == user.Id, collection: NotificationConstants.NotificationCollection)
            .ListAsync(TestContext.Current.CancellationToken)).ToArray());

    [Fact]
    public async Task ThePurge_DeletesAWholeBatch_NotOnlyTheFirst()
    {
        // Arrange: deleting one also deletes its signature request, its timeline and its charges.
        var ended = new[] { await CreateEndedAsync(), await CreateEndedAsync(), await CreateEndedAsync() };

        foreach (var requested in ended)
        {
            await SetRetainUntilAsync(requested.Authorization.ItemId, days: -1);
        }

        // Act
        await _site.InTenantAsync(async services =>
        {
            var policy = services.GetServices<IRetentionPolicy>().OfType<PaymentAuthorizationRetentionPolicy>().Single();

            Assert.True(policy.TryGetCutoff(DateTime.UtcNow, out var cutoff));
            await policy.PurgeBatchAsync(cutoff, 100, TestContext.Current.CancellationToken);
        });

        // Assert
        foreach (var requested in ended)
        {
            Assert.Empty(await ListDocumentsAsync(requested.Authorization.ItemId));
            Assert.Null(await FindSignatureAsync(requested));
            Assert.Empty(await ListTimelineAsync(requested));
            Assert.NotNull(await _site.InTenantAsync(services => services.GetRequiredService<PaymentAuthorizationAuditStore>().FindForAuthorizationAsync(requested.Authorization.ItemId, TestContext.Current.CancellationToken)));
        }
    }

    // Every document with the id, where the store only gives the first.
    private Task<PaymentAuthorization[]> ListDocumentsAsync(string authorizationId)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<ISession>()
            .Query<PaymentAuthorization, PaymentAuthorizationIndex>(index => index.ItemId == authorizationId, collection: PaymentAuthorizationsConstants.CollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).ToArray());

    private Task EraseAsync(PersonalDataSubject subject)
        => _site.InTenantAsync(services => EraseInAsync(services, subject));

    private static Task EraseInAsync(IServiceProvider services, PersonalDataSubject subject)
        => services.GetServices<IPersonalDataContributor>()
            .Single(contributor => contributor.GetType().Name == "PaymentAuthorizationPersonalDataContributor")
            .AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "(erased)", new PersonalDataAnonymizeResult()), TestContext.Current.CancellationToken);

    private Task<PaymentAuthorizationResult> RevokeAsync(string authorizationId, string userId)
        => _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = authorizationId,
            UserId = userId,
            ByPayer = true,
        }, TestContext.Current.CancellationToken));

    private async Task<PaymentAuthorizationResult> CreateSignedButWaitingAsync(int daysAgo)
    {
        var requested = await RequestAsync(await CreatePayerAsync());
        await SignAsync(requested);
        await ChangeAsync(requested.Authorization.ItemId, authorization =>
        {
            authorization.Status = PaymentAuthorizationStatus.Pending;
            authorization.GrantedUtc = null;
            authorization.CreatedUtc = DateTime.UtcNow.AddDays(-daysAgo);
        });

        return requested;
    }

    private Task<int> RunMaintenanceAsync()
        => _site.InTenantAsync(services => services.GetRequiredService<PaymentAuthorizationMaintenance>().RunAsync(TestContext.Current.CancellationToken));

    private Task MoveToLastYearAsync(PaymentAuthorizationReservation reservation)
        => _site.InTenantAsync(async services =>
        {
            var uses = services.GetRequiredService<PaymentAuthorizationUseStore>();
            var use = await uses.FindByKeyAsync(reservation.Use.ChargeKey, TestContext.Current.CancellationToken);
            use.Day = use.Day.AddYears(-1);
            await uses.UpdateAsync(use, TestContext.Current.CancellationToken);
        });

    private Task SetBaseUrlAsync(string baseUrl)
        => _site.InTenantAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.BaseUrl = baseUrl;
            await siteService.UpdateSiteSettingsAsync(site);
        });

    private Task<SignatureRequest> FindSignatureAsync(PaymentAuthorizationResult requested)
        => _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().FindAsync(requested.Authorization.SignatureRequestId, TestContext.Current.CancellationToken));

    private Task<IReadOnlyList<TimelineEntry>> ListTimelineAsync(PaymentAuthorizationResult requested)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<ITimelineService>().ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(PaymentAuthorizationsConstants.RecordKind, requested.Authorization.ItemId),
            IncludeInternal = true,
        }, TestContext.Current.CancellationToken)).Entries);
}
