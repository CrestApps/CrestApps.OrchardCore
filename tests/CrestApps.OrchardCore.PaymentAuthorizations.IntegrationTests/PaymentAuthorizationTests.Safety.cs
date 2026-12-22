using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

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
        Assert.Equal((SignatureRequestStatus.Pending, before.ExpiresUtc), (untouched.Status, untouched.ExpiresUtc));

        Assert.Contains("/new-link", adminPage, StringComparison.Ordinal);
        Assert.True(renewed.ExpiresUtc > before.ExpiresUtc);
        Assert.False(string.IsNullOrEmpty(Assert.Single(seen.LinkViews).UserId));
        Assert.Contains("data-payment-authorization-link-shown", details, StringComparison.Ordinal);
        Assert.Contains("See the signature request", details, StringComparison.Ordinal);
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

    private Task EraseAsync(PersonalDataSubject subject)
        => _site.InTenantAsync(async services =>
        {
            var contributor = services.GetServices<IPersonalDataContributor>()
                .Single(contributor => contributor.GetType().Name == "PaymentAuthorizationPersonalDataContributor");

            await contributor.AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "(erased)", new PersonalDataAnonymizeResult()), TestContext.Current.CancellationToken);
        });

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

    private Task RunMaintenanceAsync()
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
