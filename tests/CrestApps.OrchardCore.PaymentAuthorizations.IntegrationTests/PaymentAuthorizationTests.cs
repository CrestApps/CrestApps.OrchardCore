using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Deployments;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Retention;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// A payment authorization from the request to its end, on a real site: signing grants it once, only the charges it
/// allows are counted, revoking ends it for good, a payer sees only their own, the copy is queued, an old one is deleted
/// with an audit row left, and recipes and deployment plans move the texts.
/// </summary>
public sealed partial class PaymentAuthorizationTests : IClassFixture<PaymentAuthorizationsSiteFixture>
{
    private const string Method = "pm_contoso_checking";

    private readonly PaymentAuthorizationsSiteFixture _site;
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    public PaymentAuthorizationTests(PaymentAuthorizationsSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SigningTheRequest_GrantsIt_QueuesTheCopy_AndRevokingEndsItForGood()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        var before = await FindActiveAsync(payer);

        // Act
        await SignAsync(requested);
        var granted = await FindAsync(requested);
        var active = await FindActiveAsync(payer);

        var revoked = await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = granted.ItemId,
            UserId = payer.Id,
            ByPayer = true,
            Reason = "The plan ended.",
        }, TestContext.Current.CancellationToken));

        // The signature observer runs again, late.
        var late = await RecordAgainAsync(granted);
        var ended = await FindAsync(requested);
        var after = await FindActiveAsync(payer);

        // Assert
        Assert.Null(before);
        Assert.Equal(PaymentAuthorizationStatus.Active, granted.Status);
        Assert.NotNull(granted.GrantedUtc);
        Assert.Equal(granted.ItemId, active?.ItemId);
        Assert.True(revoked.Changed);
        Assert.False(late.Changed);
        Assert.Equal(PaymentAuthorizationStatus.Revoked, ended.Status);
        Assert.True(ended.RevokedByPayer);
        Assert.Equal((payer.Id, "The plan ended."), (ended.RevokedByUserId, ended.EndReason));
        Assert.Equal(ended.EndedUtc?.AddYears(PaymentAuthorizationSettings.DefaultRetentionYears), ended.RetainUntilUtc);
        Assert.Null(after);

        // The observers were told once each, after the change was saved.
        var told = _site.Observed.Of(granted.ItemId);
        Assert.Equal(2, told.Length);
        Assert.Equal(("Granted", (PaymentAuthorizationStatus?)PaymentAuthorizationStatus.Active), told[0]);
        Assert.Equal(("Revoked", (PaymentAuthorizationStatus?)PaymentAuthorizationStatus.Revoked), told[1]);

        // No e-mail provider is set up, so the copies wait in the outbox.
        var emails = await ListEmailsAsync(granted.ItemId);
        var copy = Assert.Single(emails, email => email.Kind == PaymentAuthorizationsConstants.EmailKinds.Copy);
        Assert.Equal(granted.SignerEmail, copy.To);
        Assert.Contains("authorizes", copy.Text, StringComparison.Ordinal);
        Assert.Single(emails, email => email.Kind == PaymentAuthorizationsConstants.EmailKinds.Revoked);
    }

    [Fact]
    public async Task RecordingTheSameSignatureTwice_GrantsOnce()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);
        var granted = await FindAsync(requested);

        // Act
        var again = await RecordAgainAsync(granted);

        // Assert
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
        Assert.False(again.Changed);
        Assert.Single(_site.Observed.Of(granted.ItemId));
        Assert.Single(await ListEmailsAsync(granted.ItemId));
    }

    [Fact]
    public async Task AnUnsignedRequestThatIsWithdrawn_IsNeverGranted()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        var token = await CreateTokenAsync(requested);

        // Act
        await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = requested.Authorization.ItemId,
        }, TestContext.Current.CancellationToken));
        var signed = await _site.InTenantAsync(services => services.GetRequiredService<ISignatureRequestService>().SignAsync(token, Typed(), TestContext.Current.CancellationToken));

        // Assert
        Assert.False(signed.Succeeded);
        Assert.Equal(PaymentAuthorizationStatus.Cancelled, (await FindAsync(requested)).Status);
        Assert.Empty(_site.Observed.Of(requested.Authorization.ItemId));
    }

    [Fact]
    public async Task TwoChargesAtOnce_CantBothUseTheLastOneOfThePeriod()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);

        // Act
        var reservations = await Task.WhenAll(Enumerable.Range(0, 4).Select(number => ReserveAsync(payer, 50, $"{payer.Id}-{number}")));
        var won = Assert.Single(reservations, reservation => reservation.Succeeded);
        var retried = await ReserveAsync(payer, 50, won.Use.ChargeKey);
        var another = await ReserveAsync(payer, 50, $"{payer.Id}-late");

        var released = await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().ReleaseAsync(won.Authorization.ItemId, won.Use.ChargeKey, TestContext.Current.CancellationToken));
        var afterRelease = await ReserveAsync(payer, 50, $"{payer.Id}-next");

        // Assert
        Assert.True(retried.Succeeded);
        Assert.Equal(won.Use.ItemId, retried.Use.ItemId);
        Assert.False(another.Succeeded);
        Assert.True(released);
        Assert.True(afterRelease.Succeeded);
    }

    [Fact]
    public async Task AChargeItDoesntAllow_IsNeverCounted()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var other = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);

        // Act and assert
        Assert.False((await ReserveAsync(payer, 100.01m, $"{payer.Id}-amount")).Succeeded);
        Assert.False((await ReserveAsync(other, 50, $"{payer.Id}-payer")).Succeeded);
        Assert.False((await ReserveAsync(payer, 50, $"{payer.Id}-method", method: "pm_other")).Succeeded);
        Assert.False((await ReserveAsync(payer, 50, $"{payer.Id}-rail", rail: PaymentAuthorizationsConstants.Rails.Card)).Succeeded);
        Assert.False((await ReserveAsync(payer, 50, $"{payer.Id}-unknown", rail: "Unknown")).Succeeded);
        Assert.False((await ReserveAsync(payer, 50, $"{payer.Id}-currency", currency: "EUR")).Succeeded);
        Assert.True((await ReserveAsync(payer, 100, $"{payer.Id}-allowed")).Succeeded);
    }

    [Fact]
    public async Task APayer_SignsAndRevokesTheirOwn_AndNeverSeesAnothers()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var stranger = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        var id = requested.Authorization.ItemId;
        using var client = await _site.CreateClientAsync(NameOf(payer));
        using var strangerClient = await _site.CreateClientAsync(NameOf(stranger));
        using var anonymous = await _site.CreateClientAsync();
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act and assert: another payer, a guessed id and an anonymous visitor.
        Assert.DoesNotContain(id, await strangerClient.GetStringAsync("payment-authorizations", cancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await strangerClient.GetAsync($"payment-authorizations/{id}", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await strangerClient.GetAsync($"payment-authorizations/{id}/signed-copy", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("payment-authorizations/guessed", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync($"payment-authorizations/{id}", cancellationToken)).StatusCode);

        // The payer opens the signing page from their own page.
        Assert.Contains(id, await client.GetStringAsync("payment-authorizations", cancellationToken), StringComparison.Ordinal);
        using var details = await client.GetAsync($"payment-authorizations/{id}", cancellationToken);
        var page = await details.Content.ReadAsStringAsync(cancellationToken);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.True(details.Headers.CacheControl?.NoStore);

        var token = OrchardTestHost.AntiforgeryToken(page);
        var strangerToken = OrchardTestHost.AntiforgeryToken(await strangerClient.GetStringAsync("ChangePassword", cancellationToken));
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(strangerClient, $"payment-authorizations/{id}/revoke", strangerToken, ("Confirm", "true"))).StatusCode);

        using var review = await PostAsync(client, $"payment-authorizations/{id}/review", token);
        Assert.Equal(HttpStatusCode.Redirect, review.StatusCode);
        using var opened = await client.GetAsync(review.Headers.Location, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        var signPage = await client.GetStringAsync(opened.Headers.Location, cancellationToken);
        using var signed = await PostAsync(client, opened.Headers.Location.ToString(), OrchardTestHost.AntiforgeryToken(signPage),
            ("SignerName", "Pat Payer"), ("Method", nameof(AssentMethod.Typed)), ("TypedName", "Pat Payer"), ("Agree", "true"));
        Assert.True(signed.IsSuccessStatusCode || signed.StatusCode == HttpStatusCode.Redirect, $"Signing answered {signed.StatusCode}.");
        Assert.Equal(PaymentAuthorizationStatus.Active, (await FindAsync(requested)).Status);
        Assert.Equal("application/pdf", (await client.GetAsync($"payment-authorizations/{id}/signed-copy", cancellationToken)).Content.Headers.ContentType?.MediaType);

        // Revoking needs the confirmation.
        using var unconfirmed = await PostAsync(client, $"payment-authorizations/{id}/revoke", token);
        Assert.Equal(HttpStatusCode.OK, unconfirmed.StatusCode);
        Assert.Equal(PaymentAuthorizationStatus.Active, (await FindAsync(requested)).Status);

        using var confirmed = await PostAsync(client, $"payment-authorizations/{id}/revoke", token, ("Confirm", "true"));
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        Assert.Equal(PaymentAuthorizationStatus.Revoked, (await FindAsync(requested)).Status);

        // The admin pages are closed to them.
        Assert.False((await client.GetAsync($"Admin/payment-authorizations/{id}", cancellationToken)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task ThePurge_DeletesWhatIsPastItsTime_KeepsAnAuditRow_AndLeavesTheRest()
    {
        // Arrange: one ended long ago, one that ended today, and one in force with a wrong date to be kept until.
        var old = await CreateEndedAsync();
        var recent = await CreateEndedAsync();
        var active = await RequestAsync(await CreatePayerAsync());
        await SignAsync(active);
        Assert.NotEmpty(await ListTimelineAsync(old));

        await SetRetainUntilAsync(old.Authorization.ItemId, days: -1);
        await SetRetainUntilAsync(active.Authorization.ItemId, days: -1);

        // Act
        await _site.InTenantAsync(async services =>
        {
            var policy = services.GetServices<IRetentionPolicy>().OfType<PaymentAuthorizationRetentionPolicy>().Single();
            var now = services.GetRequiredService<IClock>().UtcNow;

            Assert.True(policy.TryGetCutoff(now, out var cutoff));
            await policy.PurgeBatchAsync(cutoff, 100, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Null(await FindAsync(old));
        Assert.NotNull(await FindAsync(recent));
        Assert.Equal(PaymentAuthorizationStatus.Active, (await FindAsync(active)).Status);

        var (audit, signature, uses) = await _site.InTenantAsync(async services => (
            await services.GetRequiredService<PaymentAuthorizationAuditStore>().FindForAuthorizationAsync(old.Authorization.ItemId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<ISignatureRequestService>().FindAsync(old.Authorization.SignatureRequestId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<PaymentAuthorizationUseStore>().ListAsync(old.Authorization.ItemId, 10, TestContext.Current.CancellationToken)));

        Assert.Equal((old.Authorization.TextSha256, 1), (audit?.TextSha256, audit?.ChargeCount ?? 0));
        Assert.Equal(PaymentAuthorizationStatus.Revoked, audit.Status);
        Assert.Null(signature);
        Assert.Empty(uses);

        // Its timeline named the signer; the timelines of the others stay.
        Assert.Empty(await ListTimelineAsync(old));
        Assert.NotEmpty(await ListTimelineAsync(recent));
    }

    [Fact]
    public async Task ARecipeChangesTheText_ForNewAuthorizationsOnly_AndTheDeploymentStepExportsIt()
    {
        // Arrange
        var payer = await CreatePayerAsync();
        var before = await RequestAsync(payer, PaymentAuthorizationsConstants.Rails.Card);
        await SignAsync(before);

        // Act
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            ["RetentionYears"] = 3,
            ["Templates"] = new JsonArray(new JsonObject
            {
                ["Rail"] = PaymentAuthorizationsConstants.Rails.Card,
                ["Text"] = "{{ Payer.Name }} agrees to the new card text.",
            }),
        });
        var after = await RequestAsync(payer, PaymentAuthorizationsConstants.Rails.Card);
        var kept = await FindAsync(before);
        var step = await ExportAsync();

        // A second run of the same step makes no new version.
        await _site.RunRecipeAsync(step.DeepClone());
        var settings = await _site.InTenantAsync(services => services.GetRequiredService<ISiteService>().GetSettingsAsync<PaymentAuthorizationSettings>());

        // Assert
        Assert.Equal(before.Authorization.Text, kept.Text);
        Assert.Equal(AssentHashing.Sha256(kept.Text), kept.TextSha256);
        Assert.StartsWith("default-", kept.TextVersion, StringComparison.Ordinal);
        Assert.Contains("agrees to the new card text", after.Authorization.Text, StringComparison.Ordinal);
        Assert.Equal("1", after.Authorization.TextVersion);
        Assert.Equal(3, step["RetentionYears"]?.GetValue<int>());
        Assert.Equal((1, 3), (settings.Templates[PaymentAuthorizationsConstants.Rails.Card].Version, settings.RetentionYears));

        // The other tests expect the usual time.
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            ["RetentionYears"] = PaymentAuthorizationSettings.DefaultRetentionYears,
        });
    }

    private async Task<PaymentAuthorizationResult> CreateEndedAsync()
    {
        var payer = await CreatePayerAsync();
        var requested = await RequestAsync(payer);
        await SignAsync(requested);
        Assert.True((await ReserveAsync(payer, 10, $"{payer.Id}-ended")).Succeeded);

        var revoked = await _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = requested.Authorization.ItemId,
        }, TestContext.Current.CancellationToken));

        Assert.True(revoked.Changed);

        return requested;
    }

    private Task SetRetainUntilAsync(string authorizationId, int days)
        => ChangeAsync(authorizationId, authorization => authorization.RetainUntilUtc = DateTime.UtcNow.AddDays(days));

    // Puts an authorization in a state no page can, such as one an interrupted request left behind.
    private Task ChangeAsync(string authorizationId, Action<PaymentAuthorization> change)
        => _site.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<PaymentAuthorizationStore>();
            var authorization = await store.FindByIdAsync(authorizationId, TestContext.Current.CancellationToken);
            change(authorization);
            await store.UpdateAsync(authorization, TestContext.Current.CancellationToken);
        });

    private Task<JsonObject> ExportAsync()
        => _site.InTenantAsync(async services =>
        {
            var result = new DeploymentPlanResult(new MemoryFileBuilder(), new RecipeDescriptor { Name = "PaymentAuthorizations" });

            foreach (var source in services.GetServices<IDeploymentSource>())
            {
                await source.ProcessDeploymentStepAsync(new PaymentAuthorizationSettingsDeploymentStep(), result);
            }

            return Assert.Single(result.Steps);
        });

    // The payer's name is the user's, so tests can sign in as them. It has only letters: many digits in it would be masked.
    private async Task<PartyRef> CreatePayerAsync()
    {
        var name = "payer" + RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz", 12);
        var userId = await _site.InTenantAsync(services => OrchardTestHost.CreateUserAsync(services, name));

        _names[userId] = name;

        return new PartyRef(PartyKinds.User, userId);
    }

    private string NameOf(PartyRef payer)
        => _names[payer.Id];

    private Task<PaymentAuthorizationResult> RequestAsync(PartyRef payer, string rail = PaymentAuthorizationsConstants.Rails.BankDebit, Action<PaymentAuthorizationCreate> change = null)
        => _site.InTenantAsync(async services =>
        {
            var create = new PaymentAuthorizationCreate
            {
                Payer = payer,
                PayerName = NameOf(payer),
                Rail = rail,
                MethodReference = Method,
                MethodLabel = "Contoso Bank",
                Last4 = "6789",
                HolderType = rail == PaymentAuthorizationsConstants.Rails.BankDebit ? BankAccountHolderType.Consumer : null,
                Scope = new PaymentAuthorizationScope
                {
                    SourceScope = PaymentAuthorizationSourceScope.Any,
                    MaxAmount = 100,
                    Currency = "USD",
                    Frequency = PaymentAuthorizationFrequency.Yearly,
                },
                SignerName = "Pat Payer",
                SignerEmail = NameOf(payer) + "@example.com",
                SignerUserId = payer.Id,
            };
            change?.Invoke(create);

            var result = await services.GetRequiredService<IPaymentAuthorizationService>().RequestAsync(create, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result;
        });

    private async Task SignAsync(PaymentAuthorizationResult requested, string signerName = "Pat Payer")
    {
        var token = await CreateTokenAsync(requested);

        await _site.InTenantAsync(async services =>
        {
            var signed = await services.GetRequiredService<ISignatureRequestService>().SignAsync(token, Typed(signerName), TestContext.Current.CancellationToken);

            Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));
        });
    }

    private Task<string> CreateTokenAsync(PaymentAuthorizationResult requested)
        => _site.InTenantAsync(async services => services.GetRequiredService<SignatureLinks>().CreateToken(
            await services.GetRequiredService<ISignatureRequestService>().FindAsync(requested.Authorization.SignatureRequestId, TestContext.Current.CancellationToken)));

    private Task<PaymentAuthorizationResult> RecordAgainAsync(PaymentAuthorization authorization)
        => _site.InTenantAsync(async services => await services.GetRequiredService<IPaymentAuthorizationService>().RecordAsync(
            await services.GetRequiredService<ISignatureRequestService>().FindAsync(authorization.SignatureRequestId, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken));

    private Task<PaymentAuthorization> FindAsync(PaymentAuthorizationResult requested)
        => _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().FindAsync(requested.Authorization.ItemId, TestContext.Current.CancellationToken));

    private Task<PaymentAuthorization> FindActiveAsync(PartyRef payer)
        => _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().GetActiveForAsync(Charge(payer, 50), TestContext.Current.CancellationToken));

    private Task<PaymentAuthorizationReservation> ReserveAsync(PartyRef payer, decimal amount, string key, string method = Method, string rail = PaymentAuthorizationsConstants.Rails.BankDebit, string currency = "USD")
        => _site.InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().ReserveAsync(Charge(payer, amount, method, rail, currency), key, TestContext.Current.CancellationToken));

    private static PaymentAuthorizationQuery Charge(PartyRef payer, decimal amount, string method = Method, string rail = PaymentAuthorizationsConstants.Rails.BankDebit, string currency = "USD")
        => new()
        {
            Payer = payer,
            Rail = rail,
            MethodReference = method,
            Amount = amount,
            Currency = currency,
            Sources = [new RecordRef("TestRecord", "1")],
        };

    private Task<TemplatedEmailOutboxItem[]> ListEmailsAsync(string authorizationId)
        => _site.InTenantAsync(async services =>
        {
            var source = new RecordRef(PaymentAuthorizationsConstants.RecordKind, authorizationId).ToString();
            var emails = await services.GetRequiredService<ISession>()
                .Query<TemplatedEmailOutboxItem, TemplatedEmailOutboxIndex>(index => index.Source == source, collection: TemplatedEmailOutboxStorage.CollectionName)
                .ListAsync(TestContext.Current.CancellationToken);

            return emails.ToArray();
        });

    private static SignatureSubmission Typed(string signerName = "Pat Payer")
        => new()
        {
            SignerName = signerName,
            Method = AssentMethod.Typed,
            TypedName = signerName,
            Agreed = true,
            UserAgent = "PaymentAuthorizationsTests/1.0",
        };

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string address, string token, params (string Name, string Value)[] fields)
        => client.PostAsync(address, new FormUrlEncodedContent(fields
            .Select(field => KeyValuePair.Create(field.Name, field.Value))
            .Append(KeyValuePair.Create("__RequestVerificationToken", token))), TestContext.Current.CancellationToken);

    private sealed class MemoryFileBuilder : IFileBuilder
    {
        public Task SetFileAsync(string subpath, Stream stream)
            => Task.CompletedTask;
    }
}
