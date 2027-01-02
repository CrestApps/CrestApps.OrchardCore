using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Providers;
using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.QuickBooksOnline;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.Xero;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.OAuth;
using CrestApps.OrchardCore.Tests.Agent.Secrets;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// The QuickBooks Online and Xero providers against payloads recorded from the packages' documented APIs (no live
/// calls): what is sent, with its idempotency key and token, and how answers, errors and webhooks are read.
/// </summary>
public sealed class AccountingProviderTests
{
    private const string RefreshSecret = "Accounting.RefreshToken";

    [Fact]
    public async Task QuickBooksOnline_CreatesAnInvoice_WithItsRequestId_AndKeepsTheRotatedRefreshToken()
    {
        // Arrange
        var harness = new ProviderHarness("4620816365", (request, _) => request.RequestUri.AbsolutePath switch
        {
            "/oauth2/v1/tokens/bearer" => StubHttpHandler.Json(QuickBooksToken),
            "/v3/company/4620816365/invoice" => StubHttpHandler.Json(QuickBooksInvoiceCreated),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var provider = harness.QuickBooks();

        // Act
        var first = await provider.CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);
        var second = await provider.CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded, first.Error);
        Assert.Equal("130", first.ExternalId);
        Assert.Equal("INV-0001", first.ExternalName);
        Assert.True(second.Succeeded);

        var token = Assert.Single(harness.Handler.Requests, request => request.Uri.AbsolutePath.EndsWith("/bearer", StringComparison.Ordinal));
        Assert.StartsWith("Basic ", token.Authorization, StringComparison.Ordinal);
        Assert.Contains("grant_type=refresh_token", token.Body, StringComparison.Ordinal);
        Assert.Contains("refresh_token=RT-OLD", token.Body, StringComparison.Ordinal);
        Assert.Equal("RT-NEW", harness.RefreshToken);

        var invoice = harness.Handler.Requests.First(request => request.Uri.AbsolutePath.EndsWith("/invoice", StringComparison.Ordinal));
        Assert.Equal(HttpMethod.Post, invoice.Method);
        Assert.Contains("requestid=entry-1", invoice.Uri.Query, StringComparison.Ordinal);
        Assert.Contains("minorversion=75", invoice.Uri.Query, StringComparison.Ordinal);
        Assert.Equal("Bearer AT-1", invoice.Authorization);

        var body = JsonNode.Parse(invoice.Body);
        Assert.Equal("INV-0001", body["DocNumber"].GetValue<string>());
        Assert.Equal("2026-11-16", body["TxnDate"].GetValue<string>());
        Assert.Equal("2026-12-16", body["DueDate"].GetValue<string>());
        Assert.Equal("58", body["CustomerRef"]["value"].GetValue<string>());
        Assert.Equal("USD", body["CurrencyRef"]["value"].GetValue<string>());
        Assert.Equal(10m, body["TxnTaxDetail"]["TotalTax"].GetValue<decimal>());
        var line = body["Line"][0];
        Assert.Equal("SalesItemLineDetail", line["DetailType"].GetValue<string>());
        Assert.Equal(100m, line["Amount"].GetValue<decimal>());
        Assert.Equal("1", line["SalesItemLineDetail"]["ItemRef"]["value"].GetValue<string>());
        Assert.Equal(2m, line["SalesItemLineDetail"]["Qty"].GetValue<decimal>());
        Assert.Equal(50m, line["SalesItemLineDetail"]["UnitPrice"].GetValue<decimal>());
        Assert.Equal("TAX", line["SalesItemLineDetail"]["TaxCodeRef"]["value"].GetValue<string>());
    }

    [Fact]
    public async Task QuickBooksOnline_AnExpiredAccessToken_IsRefreshedAndTheCallMadeOnceMore()
    {
        // Arrange
        var invoiceCalls = 0;
        var harness = new ProviderHarness("4620816365", (request, _) =>
        {
            if (request.RequestUri.AbsolutePath.EndsWith("/bearer", StringComparison.Ordinal))
            {
                return StubHttpHandler.Json(QuickBooksToken);
            }

            return ++invoiceCalls == 1
                ? StubHttpHandler.Json("""{"fault":{"error":[{"message":"message=AuthenticationFailed; errorCode=003200; statusCode=401","code":"3200"}],"type":"AUTHENTICATION"}}""", HttpStatusCode.Unauthorized)
                : StubHttpHandler.Json(QuickBooksInvoiceCreated);
        });

        // Act
        var result = await harness.QuickBooks().CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(2, invoiceCalls);
        Assert.Equal(2, harness.Handler.Requests.Count(request => request.Uri.AbsolutePath.EndsWith("/bearer", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task QuickBooksOnline_AValidationFault_IsNotRetried_AndAThrottledCall_Is()
    {
        // Arrange
        var status = HttpStatusCode.BadRequest;
        var harness = new ProviderHarness("4620816365", (request, _) => request.RequestUri.AbsolutePath.EndsWith("/bearer", StringComparison.Ordinal)
            ? StubHttpHandler.Json(QuickBooksToken)
            : status == HttpStatusCode.BadRequest
                ? StubHttpHandler.Json(QuickBooksValidationFault, status)
                : new HttpResponseMessage(status));
        var provider = harness.QuickBooks();

        // Act
        var refused = await provider.CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);
        status = HttpStatusCode.TooManyRequests;
        var throttled = await provider.CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);
        status = HttpStatusCode.ServiceUnavailable;
        var down = await provider.CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.False(refused.CanRetry);
        Assert.Contains("error 6140", refused.Error, StringComparison.Ordinal);
        Assert.Contains("Duplicate Document Number Error", refused.Error, StringComparison.Ordinal);
        Assert.True(throttled.CanRetry);
        Assert.True(down.CanRetry);
    }

    [Fact]
    public async Task QuickBooksOnline_ARevokedRefreshToken_FailsUntilTheConnectionIsRenewed()
    {
        // Arrange
        var harness = new ProviderHarness("4620816365", (request, _) => StubHttpHandler.Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest));

        // Act
        var result = await harness.QuickBooks().CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.CanRetry);
        Assert.Contains("invalid_grant", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Uri.AbsolutePath.EndsWith("/invoice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task QuickBooksOnline_ReadsAPayment_AndTheInvoicesItPaid()
    {
        // Arrange
        var harness = new ProviderHarness("4620816365", (request, _) => request.RequestUri.AbsolutePath switch
        {
            "/oauth2/v1/tokens/bearer" => StubHttpHandler.Json(QuickBooksToken),
            "/v3/company/4620816365/payment/163" => StubHttpHandler.Json(QuickBooksPayment),
            "/v3/company/4620816365/invoice/130" => StubHttpHandler.Json("""{"Invoice":{"Id":"130","LinkedTxn":[{"TxnId":"163","TxnType":"Payment"},{"TxnId":"9","TxnType":"Estimate"}]},"time":"2026-11-16T09:00:00-08:00"}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var provider = harness.QuickBooks();

        // Act
        var direct = await provider.GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "163", "1"), TestContext.Current.CancellationToken);
        var throughInvoice = await provider.GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Invoice, "130", "1"), TestContext.Current.CancellationToken);

        // Assert
        foreach (var result in new[] { direct, throughInvoice })
        {
            Assert.True(result.Succeeded, result.Error);
            var payment = Assert.Single(result.Payments);
            Assert.Equal("163", payment.ExternalId);
            Assert.Equal("USD", payment.Currency);
            Assert.Equal("CHK-1001", payment.Reference);
            Assert.Equal(new DateOnly(2026, 11, 15), payment.ReceivedDate);
            Assert.False(payment.Voided);
            Assert.Equal([new AccountingPaymentApplication("130", 900m), new AccountingPaymentApplication("131", 100m)], payment.Applications);
        }
    }

    [Fact]
    public async Task QuickBooksOnline_ACreditMemoAppliedThroughAPayment_IsNotImportedAsMoney()
    {
        // Arrange: invoice 130 of 1,000 and credit memo 140 of 100. QuickBooks Online applies the credit memo with a
        // payment of zero whose lines link the invoice (the 100 taken off it) and the credit memo (the 100 used); a later
        // payment of 300 cash with 50 more credit links the invoice at 350.
        var harness = new ProviderHarness("4620816365", (request, _) => request.RequestUri.AbsolutePath switch
        {
            "/oauth2/v1/tokens/bearer" => StubHttpHandler.Json(QuickBooksToken),
            "/v3/company/4620816365/payment/170" => StubHttpHandler.Json(QuickBooksCreditMemoPayment),
            "/v3/company/4620816365/payment/171" => StubHttpHandler.Json(QuickBooksCashAndCreditPayment),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var provider = harness.QuickBooks();

        // Act
        var creditOnly = await provider.GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "170", "1"), TestContext.Current.CancellationToken);
        var cashAndCredit = await provider.GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "171", "1"), TestContext.Current.CancellationToken);

        // Assert: the credit applied alone is no payment (and not a voided one); only the 300 of money is.
        var applied = Assert.Single(creditOnly.Payments);
        Assert.False(applied.Voided);
        Assert.Empty(applied.Applications);

        Assert.Equal([new AccountingPaymentApplication("130", 300m)], Assert.Single(cashAndCredit.Payments).Applications);
    }

    [Fact]
    public async Task QuickBooksOnline_VoidsAnInvoice_WithItsCurrentSyncToken()
    {
        // Arrange
        var harness = new ProviderHarness("4620816365", (request, _) => (request.Method.Method, request.RequestUri.AbsolutePath) switch
        {
            (_, "/oauth2/v1/tokens/bearer") => StubHttpHandler.Json(QuickBooksToken),
            ("GET", "/v3/company/4620816365/invoice/130") => StubHttpHandler.Json("""{"Invoice":{"Id":"130","SyncToken":"3","DocNumber":"INV-0001","TotalAmt":1000.00},"time":"2026-11-16T09:00:00-08:00"}"""),
            ("POST", "/v3/company/4620816365/invoice") => StubHttpHandler.Json("""{"Invoice":{"Id":"130","SyncToken":"4","DocNumber":"INV-0001","TotalAmt":0,"PrivateNote":"Voided"},"time":"2026-11-16T09:00:00-08:00"}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        // Act
        var result = await ((IAccountingProvider)harness.QuickBooks()).VoidInvoiceAsync("130", "entry-void-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        var call = harness.Handler.Requests.Single(request => request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/invoice", StringComparison.Ordinal));
        Assert.Contains("operation=void", call.Uri.Query, StringComparison.Ordinal);
        Assert.Contains("requestid=entry-void-1", call.Uri.Query, StringComparison.Ordinal);
        var body = JsonNode.Parse(call.Body);
        Assert.Equal("130", body["Id"].GetValue<string>());
        Assert.Equal("3", body["SyncToken"].GetValue<string>());
    }

    [Fact]
    public async Task Xero_VoidsAnInvoice_AndAnInvoiceVoidedAlreadyCountsAsVoided()
    {
        // Arrange
        var voidStatus = HttpStatusCode.OK;
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => (request.Method.Method, request.RequestUri.AbsolutePath) switch
        {
            (_, "/connect/token") => StubHttpHandler.Json(XeroToken),
            ("POST", "/api.xro/2.0/Invoices/inv-ext-1") => voidStatus == HttpStatusCode.OK
                ? StubHttpHandler.Json("""{"Invoices":[{"InvoiceID":"inv-ext-1","Status":"VOIDED"}]}""")
                : StubHttpHandler.Json("""{"ErrorNumber":10,"Type":"ValidationException","Message":"A validation exception occurred","Elements":[{"ValidationErrors":[{"Message":"This document cannot be edited as it has a payment or credit note allocated to it."}]}]}""", voidStatus),
            ("GET", "/api.xro/2.0/Invoices/inv-ext-1") => StubHttpHandler.Json("""{"Invoices":[{"InvoiceID":"inv-ext-1","Status":"PAID"}]}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        IAccountingProvider provider = harness.Xero();

        // Act
        var voided = await provider.VoidInvoiceAsync("inv-ext-1", "entry-void-1", TestContext.Current.CancellationToken);
        voidStatus = HttpStatusCode.BadRequest;
        var paid = await provider.VoidInvoiceAsync("inv-ext-1", "entry-void-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(voided.Succeeded, voided.Error);
        var sent = JsonNode.Parse(harness.Handler.Requests.First(request => request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/Invoices/inv-ext-1", StringComparison.Ordinal)).Body)["Invoices"][0];
        Assert.Equal("VOIDED", sent["Status"].GetValue<string>());
        Assert.False(paid.Succeeded);
        Assert.False(paid.CanRetry);
        Assert.Contains("payment or credit note allocated", paid.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Xero_ATaxedLineWithNoTaxRateMapped_IsRefusedBeforeItIsSent()
    {
        // Arrange
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => request.RequestUri.AbsolutePath == "/connect/token"
            ? StubHttpHandler.Json(XeroToken)
            : StubHttpHandler.Json(XeroInvoiceCreated(110m)));
        var document = Document();
        document.Lines[0].TaxCodeExternalId = null;

        // Act
        var result = await harness.Xero().CreateDocumentAsync(document, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.CanRetry);
        Assert.Contains("no Xero tax rate", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Handler.Requests, request => request.Uri.AbsolutePath.EndsWith("/Invoices", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Xero_AnInvoiceWhoseTotalAtXeroDiffersFromTheSites_FailsTheExport()
    {
        // Arrange: the tax rate mapped at Xero works out another tax than the site's.
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => request.RequestUri.AbsolutePath == "/connect/token"
            ? StubHttpHandler.Json(XeroToken)
            : StubHttpHandler.Json(XeroInvoiceCreated(115m)));

        // Act
        var result = await harness.Xero().CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.CanRetry);
        Assert.Contains("total of 115.00", result.Error, StringComparison.Ordinal);
        Assert.Contains("110.00", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Xero_AnInvoiceWhoseTotalAtXeroMatches_IsSent()
    {
        // Arrange
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => request.RequestUri.AbsolutePath == "/connect/token"
            ? StubHttpHandler.Json(XeroToken)
            : StubHttpHandler.Json(XeroInvoiceCreated(110m)));

        // Act
        var result = await harness.Xero().CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("inv-ext-9", result.ExternalId);
    }

    [Fact]
    public void QuickBooksOnline_ReadsTheWebhookOfTheSitesCompanyOnly()
    {
        // Arrange
        var provider = new ProviderHarness("4620816365", (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound)).QuickBooks();

        // Act
        var changes = provider.ReadWebhook(QuickBooksWebhook);

        // Assert
        Assert.Equal(
        [
            new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "163", "2026-11-16T17:00:00.000Z") { OccurredUtc = new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc) },
            new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Invoice, "130", "2026-11-16T17:00:01.000Z") { OccurredUtc = new DateTime(2026, 11, 16, 17, 0, 1, DateTimeKind.Utc) },
        ], changes);
    }

    [Fact]
    public void QuickBooksOnline_ReadsAPaymentVoidedOrDeleted_FromTheWebhook()
    {
        // Arrange
        var provider = new ProviderHarness("4620816365", (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound)).QuickBooks();

        // Act
        var changes = provider.ReadWebhook("""
            {"eventNotifications":[{"realmId":"4620816365","dataChangeEvent":{"entities":[{"name":"Payment","id":"163","operation":"Void","lastUpdated":"2026-11-16T17:00:00.000Z"},{"name":"Payment","id":"164","operation":"Delete","lastUpdated":"2026-11-16T17:00:01.000Z"},{"name":"Payment","id":"165","operation":"Merge","lastUpdated":"2026-11-16T17:00:02.000Z"}]}}]}
            """);

        // Assert
        Assert.Equal(["163", "164"], changes.Select(change => change.ExternalId));
        Assert.All(changes, change => Assert.Equal(AccountingSyncConstants.ChangeKinds.Payment, change.Kind));
    }

    [Fact]
    public async Task QuickBooksOnline_ADeletedPayment_IsReadAsNoPayment()
    {
        // Arrange: a deleted record is refused with 400 and error 610, not with 404.
        var harness = new ProviderHarness("4620816365", (request, _) => request.RequestUri.AbsolutePath.EndsWith("/bearer", StringComparison.Ordinal)
            ? StubHttpHandler.Json(QuickBooksToken)
            : StubHttpHandler.Json("""{"Fault":{"Error":[{"Message":"Object Not Found","Detail":"Object Not Found : Something you're trying to use has been made inactive.","code":"610","element":""}],"type":"ValidationFault"},"time":"2026-11-16T09:00:00.000-08:00"}""", HttpStatusCode.BadRequest));

        // Act
        var result = await harness.QuickBooks().GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "163", "v2"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Empty(result.Payments);
    }

    [Fact]
    public async Task Xero_CreatesACreditNote_AndAllocatesItToItsInvoice_EachWithAnIdempotencyKey()
    {
        // Arrange
        var keys = new List<string>();
        var tenants = new List<string>();
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) =>
        {
            if (request.RequestUri.AbsolutePath == "/connect/token")
            {
                return StubHttpHandler.Json(XeroToken);
            }

            keys.Add(request.Headers.TryGetValues("Idempotency-Key", out var key) ? key.Single() : null);
            tenants.Add(request.Headers.TryGetValues("xero-tenant-id", out var tenant) ? tenant.Single() : null);

            return request.RequestUri.AbsolutePath switch
            {
                "/api.xro/2.0/CreditNotes" => StubHttpHandler.Json(XeroCreditNoteCreated),
                "/api.xro/2.0/CreditNotes/8cf8c8a0-0000-4000-8000-0000000000cn/Allocations" => StubHttpHandler.Json("""{"Allocations":[{"Amount":40.00,"Invoice":{"InvoiceID":"inv-ext-1"}}]}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        var document = Document();
        document.Kind = AccountingSyncConstants.EntryKinds.CreditNote;
        document.Number = "CN-0001";
        document.RelatedExternalId = "inv-ext-1";
        document.Total = 40m;

        // Act
        var result = await harness.Xero().CreateDocumentAsync(document, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("8cf8c8a0-0000-4000-8000-0000000000cn", result.ExternalId);
        Assert.Equal(["entry-1", "entry-1-allocation"], keys);
        Assert.All(tenants, tenant => Assert.Equal("b1c5d6e7-0000-4000-8000-000000000001", tenant));

        var sent = JsonNode.Parse(harness.Handler.Requests.Single(request => request.Uri.AbsolutePath.EndsWith("/CreditNotes", StringComparison.Ordinal)).Body)["CreditNotes"][0];
        Assert.Equal("ACCRECCREDIT", sent["Type"].GetValue<string>());
        Assert.Equal("CN-0001", sent["CreditNoteNumber"].GetValue<string>());
        Assert.Equal("AUTHORISED", sent["Status"].GetValue<string>());
        Assert.Equal("Exclusive", sent["LineAmountTypes"].GetValue<string>());
        Assert.Equal("58", sent["Contact"]["ContactID"].GetValue<string>());
        Assert.Equal("1", sent["LineItems"][0]["ItemCode"].GetValue<string>());
        Assert.Equal("200", sent["LineItems"][0]["AccountCode"].GetValue<string>());
        Assert.Equal("TAX", sent["LineItems"][0]["TaxType"].GetValue<string>());

        var allocation = JsonNode.Parse(harness.Handler.Requests.Single(request => request.Uri.AbsolutePath.EndsWith("/Allocations", StringComparison.Ordinal)).Body)["Allocations"][0];
        Assert.Equal("inv-ext-1", allocation["Invoice"]["InvoiceID"].GetValue<string>());
        Assert.Equal(40m, allocation["Amount"].GetValue<decimal>());
    }

    [Fact]
    public async Task Xero_ReadsThePaymentsOfAChangedInvoice()
    {
        // Arrange
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => request.RequestUri.AbsolutePath switch
        {
            "/connect/token" => StubHttpHandler.Json(XeroToken),
            "/api.xro/2.0/Invoices/inv-ext-1" => StubHttpHandler.Json(XeroInvoiceWithPayments),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        // Act
        var result = await harness.Xero().GetPaymentsAsync(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Invoice, "inv-ext-1", "2026-11-16T17:00:00"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        var payment = Assert.Single(result.Payments);
        Assert.Equal("pay-ext-1", payment.ExternalId);
        Assert.Equal("USD", payment.Currency);
        Assert.Equal(new DateOnly(2026, 11, 15), payment.ReceivedDate);
        Assert.Equal([new AccountingPaymentApplication("inv-ext-1", 900m)], payment.Applications);
    }

    [Fact]
    public async Task Xero_AValidationError_IsReadForTheSyncLog_AndNotRetried()
    {
        // Arrange
        var harness = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (request, _) => request.RequestUri.AbsolutePath == "/connect/token"
            ? StubHttpHandler.Json(XeroToken)
            : StubHttpHandler.Json(XeroValidationError, HttpStatusCode.BadRequest));

        // Act
        var result = await harness.Xero().CreateDocumentAsync(Document(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.False(result.CanRetry);
        Assert.Equal("Xero refused the call (400): Invoice # must be unique.", result.Error);
    }

    [Fact]
    public void Xero_ReadsTheInvoiceEventsOfTheSitesOrganisationOnly()
    {
        // Arrange
        var provider = new ProviderHarness("b1c5d6e7-0000-4000-8000-000000000001", (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound)).Xero();

        // Act
        var changes = provider.ReadWebhook(XeroWebhook);
        var intentToReceive = provider.ReadWebhook("""{"events":[],"firstEventSequence":0,"lastEventSequence":0,"entropy":"S0m3r4Nd0mt3xt"}""");

        // Assert
        // Xero writes the time without an offset; it is UTC.
        Assert.Equal([new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Invoice, "inv-ext-1", "2026-11-16T17:00:00.000") { OccurredUtc = new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc) }], changes);
        Assert.Empty(intentToReceive);
    }

    [Fact]
    public void Webhooks_SignedWithTheWebhookKey_AreAccepted_AndOthersRefused()
    {
        // Arrange: both packages sign the raw body with HMAC-SHA256 and send it in Base64.
        const string key = "webhook-key";
        var signature = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(XeroWebhook)));
        var validator = AccountingWebhookEndpoint.Sha256Base64;

        // Act and assert
        Assert.Equal(AccountingSyncConstants.HmacSha256Base64Scheme, validator.Scheme);
        Assert.True(validator.IsValid(new WebhookSignatureValidationContext { Signature = signature, Secret = key, SignedContent = XeroWebhook }));
        Assert.False(validator.IsValid(new WebhookSignatureValidationContext { Signature = signature, Secret = key, SignedContent = XeroWebhook.Replace("inv-ext-1", "inv-ext-2", StringComparison.Ordinal) }));
        Assert.False(validator.IsValid(new WebhookSignatureValidationContext { Signature = signature, Secret = "another-key", SignedContent = XeroWebhook }));
    }

    private static AccountingDocument Document()
        => new()
        {
            Kind = AccountingSyncConstants.EntryKinds.Invoice,
            LocalId = "inv-1",
            Number = "INV-0001",
            IdempotencyKey = "entry-1",
            CustomerExternalId = "58",
            IssueDate = new DateOnly(2026, 11, 16),
            DueDate = new DateOnly(2026, 12, 16),
            Currency = "usd",
            TaxTotal = 10m,
            Total = 110m,
            Memo = "Invoice INV-0001",
            Lines =
            {
                new AccountingDocumentLine { LocalId = "line-1", Description = "Managed services", Quantity = 2m, UnitPrice = 50m, Amount = 100m, TaxAmount = 10m, ItemExternalId = "1", TaxCodeExternalId = "TAX" },
            },
        };

    private const string QuickBooksToken = """
        {"token_type":"bearer","expires_in":3600,"refresh_token":"RT-NEW","x_refresh_token_expires_in":8726400,"access_token":"AT-1"}
        """;

    private const string QuickBooksInvoiceCreated = """
        {"Invoice":{"Id":"130","SyncToken":"0","DocNumber":"INV-0001","TxnDate":"2026-11-16","CurrencyRef":{"value":"USD","name":"United States Dollar"},"CustomerRef":{"value":"58","name":"Acme Corporation"},"TotalAmt":110.00,"Balance":110.00},"time":"2026-11-16T09:00:00.000-08:00"}
        """;

    private const string QuickBooksValidationFault = """
        {"Fault":{"Error":[{"Message":"Duplicate Document Number Error","Detail":"Duplicate Document Number Error : You must specify a different number. This number has already been used. DocNumber=INV-0001 is assigned to TxnType=Invoice with TxnId=130","code":"6140","element":""}],"type":"ValidationFault"},"time":"2026-11-16T09:00:00.000-08:00"}
        """;

    private const string QuickBooksPayment = """
        {"Payment":{"Id":"163","SyncToken":"0","TxnDate":"2026-11-15","CurrencyRef":{"value":"USD","name":"United States Dollar"},"CustomerRef":{"value":"58","name":"Acme Corporation"},"PaymentRefNum":"CHK-1001","PaymentMethodRef":{"value":"2","name":"Check"},"TotalAmt":1000.00,"UnappliedAmt":0,"Line":[{"Amount":900.00,"LinkedTxn":[{"TxnId":"130","TxnType":"Invoice"}]},{"Amount":100.00,"LinkedTxn":[{"TxnId":"131","TxnType":"Invoice"}]}]},"time":"2026-11-16T09:00:00.000-08:00"}
        """;

    // A payment of zero that applies credit memo 140 to invoice 130, as QuickBooks Online records it.
    private const string QuickBooksCreditMemoPayment = """
        {"Payment":{"Id":"170","SyncToken":"0","TxnDate":"2026-11-17","CurrencyRef":{"value":"USD","name":"United States Dollar"},"CustomerRef":{"value":"58","name":"Acme Corporation"},"TotalAmt":0,"UnappliedAmt":0,"Line":[{"Amount":100.00,"LinkedTxn":[{"TxnId":"130","TxnType":"Invoice"}]},{"Amount":100.00,"LinkedTxn":[{"TxnId":"140","TxnType":"CreditMemo"}]}]},"time":"2026-11-17T09:00:00.000-08:00"}
        """;

    // A payment of 300 that also uses 50 of credit memo 141 on invoice 130.
    private const string QuickBooksCashAndCreditPayment = """
        {"Payment":{"Id":"171","SyncToken":"0","TxnDate":"2026-11-18","CurrencyRef":{"value":"USD","name":"United States Dollar"},"CustomerRef":{"value":"58","name":"Acme Corporation"},"PaymentRefNum":"CHK-1002","TotalAmt":300.00,"UnappliedAmt":0,"Line":[{"Amount":350.00,"LinkedTxn":[{"TxnId":"130","TxnType":"Invoice"}]},{"Amount":50.00,"LinkedTxn":[{"TxnId":"141","TxnType":"CreditMemo"}]}]},"time":"2026-11-18T09:00:00.000-08:00"}
        """;

    private static string XeroInvoiceCreated(decimal total)
        => $$"""
            {"Id":"a1b2c3d5","Status":"OK","Invoices":[{"InvoiceID":"inv-ext-9","InvoiceNumber":"INV-0001","Type":"ACCREC","Status":"AUTHORISED","SubTotal":100.00,"TotalTax":{{(total - 100m).ToString(System.Globalization.CultureInfo.InvariantCulture)}},"Total":{{total.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"CurrencyCode":"USD"}]}
            """;

    private const string QuickBooksWebhook = """
        {"eventNotifications":[{"realmId":"4620816365","dataChangeEvent":{"entities":[{"name":"Payment","id":"163","operation":"Create","lastUpdated":"2026-11-16T17:00:00.000Z"},{"name":"Invoice","id":"130","operation":"Update","lastUpdated":"2026-11-16T17:00:01.000Z"},{"name":"Invoice","id":"129","operation":"Delete","lastUpdated":"2026-11-16T17:00:02.000Z"},{"name":"Customer","id":"58","operation":"Update","lastUpdated":"2026-11-16T17:00:03.000Z"}]}},{"realmId":"9999999999","dataChangeEvent":{"entities":[{"name":"Payment","id":"7","operation":"Create","lastUpdated":"2026-11-16T17:00:00.000Z"}]}}]}
        """;

    private const string XeroToken = """
        {"id_token":"","access_token":"AT-X","expires_in":1800,"token_type":"Bearer","refresh_token":"RT-X2","scope":"accounting.transactions accounting.contacts offline_access"}
        """;

    private const string XeroCreditNoteCreated = """
        {"Id":"a1b2c3d4","Status":"OK","ProviderName":"Accounting Sync","DateTimeUTC":"\/Date(1763312400000)\/","CreditNotes":[{"CreditNoteID":"8cf8c8a0-0000-4000-8000-0000000000cn","CreditNoteNumber":"CN-0001","Type":"ACCRECCREDIT","Status":"AUTHORISED","Total":40.00,"CurrencyCode":"USD"}]}
        """;

    private const string XeroInvoiceWithPayments = """
        {"Id":"e2c1","Status":"OK","Invoices":[{"Type":"ACCREC","InvoiceID":"inv-ext-1","InvoiceNumber":"INV-0001","CurrencyCode":"USD","Status":"PAID","Total":900.00,"AmountPaid":900.00,"Payments":[{"PaymentID":"pay-ext-1","Date":"\/Date(1794700800000+0000)\/","Amount":900.00,"Reference":"CHK-1001","CurrencyRate":1.000000,"HasAccount":false,"HasValidationErrors":false}]}]}
        """;

    private const string XeroValidationError = """
        {"ErrorNumber":10,"Type":"ValidationException","Message":"A validation exception occurred","Elements":[{"InvoiceNumber":"INV-0001","ValidationErrors":[{"Message":"Invoice # must be unique."}]}]}
        """;

    private const string XeroWebhook = """
        {"events":[{"resourceUrl":"https://api.xero.com/api.xro/2.0/Invoices/inv-ext-1","resourceId":"inv-ext-1","eventDateUtc":"2026-11-16T17:00:00.000","eventType":"UPDATE","eventCategory":"INVOICE","tenantId":"b1c5d6e7-0000-4000-8000-000000000001","tenantType":"ORGANISATION"},{"resourceUrl":"https://api.xero.com/api.xro/2.0/Contacts/c1","resourceId":"c1","eventDateUtc":"2026-11-16T17:00:00.000","eventType":"UPDATE","eventCategory":"CONTACT","tenantId":"b1c5d6e7-0000-4000-8000-000000000001","tenantType":"ORGANISATION"},{"resourceUrl":"https://api.xero.com/api.xro/2.0/Invoices/other","resourceId":"other","eventDateUtc":"2026-11-16T17:00:00.000","eventType":"CREATE","eventCategory":"INVOICE","tenantId":"00000000-0000-4000-8000-000000000009","tenantType":"ORGANISATION"}],"lastEventSequence":2,"firstEventSequence":1,"entropy":"YSXCMKAQBJOEMGUZEPFZ"}
        """;

    /// <summary>
    /// A provider's world: the accounting settings, the Data Connection with the OAuth client, the refresh token secret,
    /// and the package's HTTP answers.
    /// </summary>
    private sealed class ProviderHarness
    {
        private readonly SecretToolDoubles _secrets = new();
        private readonly ISiteService _siteService;
        private readonly AccountingApiClient _api;

        public ProviderHarness(string companyId, Func<HttpRequestMessage, string, HttpResponseMessage> respond)
        {
            Handler = new StubHttpHandler(respond);

            var site = new SiteSettings();
            site.Put(new AccountingSyncSettings
            {
                ProviderName = "Any",
                ConnectionId = "connection-1",
                CompanyId = companyId,
                RefreshTokenSecretName = RefreshSecret,
                RevenueAccountId = "200",
            });

            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);
            _siteService = siteService.Object;

            var connection = new DataConnection { ItemId = "connection-1", Name = "accounting", Connector = DataConnectorConstants.Connectors.HttpApi };
            connection.Put(new HttpConnectionSettings
            {
                Authentication = new HttpAuthenticationSettings { Type = HttpAuthenticationType.OAuth2, ClientId = "client-id" },
            });

            var resolver = new Mock<IDataConnectionResolver>();
            resolver.Setup(item => item.ResolveAsync("connection-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DataConnectorContext(connection, new FakeSecrets(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [HttpAuthenticationSecrets.ClientSecret] = "client-secret" })));

            var services = new ServiceCollection();
            services.AddSingleton(resolver.Object);
            _secrets.AddTo(services);
            _secrets.Database.Add(RefreshSecret, new TextSecret { Text = "RT-OLD" }, "The refresh token.", expiresUtc: null);
            var provider = services.BuildServiceProvider();

            var httpClients = new StubHttpClientFactory(Handler);
            var accessTokens = new OAuthAccessTokenCache();
            var refreshTokens = new OAuthRefreshTokenService(
                provider.GetRequiredService<ISecretManager>(),
                new KeyedDistributedLock(),
                httpClients,
                accessTokens,
                new FixedClock { UtcNow = new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc) });

            _api = new AccountingApiClient(
                _siteService,
                httpClients,
                refreshTokens,
                accessTokens,
                NullLogger<AccountingApiClient>.Instance,
                connections: resolver.Object);
        }

        public StubHttpHandler Handler { get; }

        public string RefreshToken => (_secrets.Database.Peek(RefreshSecret) as TextSecret)?.Text;

        public QuickBooksOnlineAccountingProvider QuickBooks()
            => new(_api, _siteService);

        public XeroAccountingProvider Xero()
            => new(_api, _siteService, NullLogger<XeroAccountingProvider>.Instance);
    }
}
