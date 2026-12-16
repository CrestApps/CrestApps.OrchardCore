using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Core.Providers;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Xero;

/// <summary>
/// The Xero provider, on the Xero Accounting API (2.0). Every create carries the sync's key in the
/// <c>Idempotency-Key</c> header, which Xero answers once: a create sent again after a lost answer gives back the
/// record made the first time. An item's id at Xero is its code, because invoice lines name items by code. Xero's
/// webhooks (header <c>x-xero-signature</c>, HMAC-SHA256 in Base64 with the webhook key) report changed invoices; the
/// payments are read from the invoice.
/// </summary>
public sealed partial class XeroAccountingProvider : IAccountingProvider, IAccountingRecordSearch
{
    /// <summary>
    /// The technical name of the provider.
    /// </summary>
    public const string TechnicalName = "Xero";

    /// <summary>
    /// The name of the egress guarded HTTP client.
    /// </summary>
    public const string HttpClientName = "CrestApps.AccountingSync.Xero";

    /// <summary>
    /// The API address used when the Data Connection names none.
    /// </summary>
    public const string DefaultBaseUrl = "https://api.xero.com/api.xro/2.0";

    /// <summary>
    /// The token address used when the Data Connection names none.
    /// </summary>
    public const string DefaultTokenUrl = "https://identity.xero.com/connect/token";

    // The API's field names, which happen to match property names of this class.
    private const string NameField = "Name";

    private readonly AccountingApiClient _api;
    private readonly ISiteService _siteService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="XeroAccountingProvider"/> class.
    /// </summary>
    /// <param name="api">The API client.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="logger">The logger.</param>
    public XeroAccountingProvider(AccountingApiClient api, ISiteService siteService, ILogger<XeroAccountingProvider> logger)
    {
        _api = api;
        _siteService = siteService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => TechnicalName;

    /// <inheritdoc/>
    public string DisplayName => "Xero";

    /// <inheritdoc/>
    public string WebhookSignatureHeader => "x-xero-signature";

    /// <inheritdoc/>
    public string WebhookSignatureScheme => AccountingSyncConstants.HmacSha256Base64Scheme;

    /// <inheritdoc/>
    public async Task<string> GetNotReadyReasonAsync(CancellationToken cancellationToken = default)
        => (await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken)).Error;

    /// <inheritdoc/>
    public async Task<AccountingCallResult> FindOrCreateCustomerAsync(AccountingCustomer customer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);

        var name = Truncate(customer.Name, 255);
        var found = await GetAsync($"Contacts?where={Uri.EscapeDataString($"Name==\"{Escape(name)}\"")}", cancellationToken);

        if (found.Error is not null)
        {
            return AccountingCallResult.Failure(found.Error, found.CanRetry);
        }

        if (found.Body?["Contacts"]?.AsArray().FirstOrDefault() is { } existing)
        {
            return AccountingCallResult.Success(existing["ContactID"]?.GetValue<string>(), name);
        }

        var contact = new JsonObject { [NameField] = name };

        if (!string.IsNullOrWhiteSpace(customer.Email))
        {
            contact["EmailAddress"] = customer.Email.Trim();
        }

        if (!string.IsNullOrWhiteSpace(customer.Currency))
        {
            contact["DefaultCurrency"] = customer.Currency.ToUpperInvariant();
        }

        return await CreateAsync("Contacts", "ContactID", Key("customer", customer.LocalId), contact, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AccountingRecordOption>> SearchAsync(string kind, string query, int count, CancellationToken cancellationToken = default)
    {
        var text = query?.Trim();
        var filtered = !string.IsNullOrEmpty(text);

        // A contact is sent by its id, an item by its code and a tax rate by its tax type.
        var (path, collection, idField) = kind switch
        {
            AccountingSyncConstants.MappingKinds.Customer => (filtered ? $"Contacts?summaryOnly=true&searchTerm={Uri.EscapeDataString(text)}" : "Contacts?summaryOnly=true&page=1", "Contacts", "ContactID"),
            AccountingSyncConstants.MappingKinds.Item => ("Items", "Items", "Code"),
            AccountingSyncConstants.MappingKinds.TaxCode => ("TaxRates", "TaxRates", "TaxType"),
            _ => (null, null, null),
        };

        if (path is null)
        {
            return [];
        }

        var found = await GetAsync(path, cancellationToken);

        if (found.Error is not null)
        {
            return [];
        }

        return [.. (found.Body?[collection]?.AsArray() ?? [])
            .Where(row => row is not null)
            .Select(row => new AccountingRecordOption(row[idField]?.GetValue<string>(), row[NameField]?.GetValue<string>()))
            .Where(option => !string.IsNullOrEmpty(option.Id))
            .Where(option => !filtered || kind == AccountingSyncConstants.MappingKinds.Customer ||
                (option.Name?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false) ||
                option.Id.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(Math.Clamp(count, 1, 100))];
    }

    /// <inheritdoc/>
    public async Task<AccountingCallResult> FindOrCreateItemAsync(AccountingItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        // Invoice lines name an item by its code, so the code is the item's id here. A code is at most 30 characters.
        var code = Truncate(string.IsNullOrWhiteSpace(item.Sku) ? item.LocalId : item.Sku.Trim(), 30);
        var found = await GetAsync($"Items?where={Uri.EscapeDataString($"Code==\"{Escape(code)}\"")}", cancellationToken);

        if (found.Error is not null)
        {
            return AccountingCallResult.Failure(found.Error, found.CanRetry);
        }

        if (found.Body?["Items"]?.AsArray().FirstOrDefault() is { } existing)
        {
            return AccountingCallResult.Success(existing["Code"]?.GetValue<string>(), existing[NameField]?.GetValue<string>());
        }

        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();
        var body = new JsonObject
        {
            ["Code"] = code,
            [NameField] = Truncate(item.Name, 50),
        };

        if (!string.IsNullOrWhiteSpace(settings.RevenueAccountId))
        {
            body["SalesDetails"] = new JsonObject { ["AccountCode"] = settings.RevenueAccountId.Trim() };
        }

        var created = await CreateAsync("Items", "Code", Key("item", item.LocalId), body, cancellationToken);

        return created.Succeeded ? AccountingCallResult.Success(code, item.Name) : created;
    }

    /// <inheritdoc/>
    public async Task<AccountingCallResult> CreateDocumentAsync(AccountingDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Xero works the tax out from each line's tax rate: a taxed line sent without one would go out with Xero's default
        // rate for the account or item, often none, so the document is refused until the tax category is mapped.
        if (FindUnmappedTax(document) is { } untaxed)
        {
            return AccountingCallResult.Failure(untaxed, canRetry: false);
        }

        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();
        var isCredit = string.Equals(document.Kind, AccountingSyncConstants.EntryKinds.CreditNote, StringComparison.Ordinal);
        var body = BuildDocument(document, isCredit, settings);

        var (created, xeroTotal) = isCredit
            ? await CreateRecordAsync("CreditNotes", "CreditNoteID", document.IdempotencyKey, body, cancellationToken)
            : await CreateRecordAsync("Invoices", "InvoiceID", document.IdempotencyKey, body, cancellationToken);

        if (!created.Succeeded)
        {
            return created;
        }

        // The total Xero worked out must be the site's: a tax rate that doesn't match the site's tax gives another total,
        // which would leave the package owed another amount than the customer was billed. The document stays in Xero
        // (a create sent again gives it back), so the entry fails for a person to correct it there.
        if (xeroTotal is { } total && total != document.Total)
        {
            return AccountingCallResult.Failure(
                string.Create(CultureInfo.InvariantCulture, $"Xero created {(isCredit ? "credit note" : "invoice")} {created.ExternalName ?? created.ExternalId} with a total of {total:0.00######} {document.Currency?.ToUpperInvariant()}, but the site's total is {document.Total:0.00######}: check the tax rates mapped to the site's tax categories, then correct or void it in Xero."),
                canRetry: false);
        }

        if (!isCredit || string.IsNullOrEmpty(document.RelatedExternalId))
        {
            return created;
        }

        // Allocate the credit to its invoice. An allocation Xero refuses (the invoice was paid in full meanwhile) leaves
        // the credit note unallocated, to be allocated or refunded at Xero; the credit note itself was made.
        var allocation = new JsonObject
        {
            ["Allocations"] = new JsonArray(new JsonObject
            {
                ["Invoice"] = new JsonObject { ["InvoiceID"] = document.RelatedExternalId },
                ["Amount"] = document.Total,
                ["Date"] = Date(document.IssueDate),
            }),
        };

        var allocated = await SendAsync(HttpMethod.Put, $"CreditNotes/{Uri.EscapeDataString(created.ExternalId)}/Allocations", $"{document.IdempotencyKey}-allocation", allocation, cancellationToken);

        if (!allocated.Succeeded)
        {
            if (allocated.CanRetry)
            {
                return AccountingCallResult.Failure(ReadError(allocated), canRetry: true);
            }

            _logger.LogWarning("Xero did not allocate credit note {CreditNoteId} to invoice {InvoiceId}: {Error}", created.ExternalId.SanitizeLogValue(), document.RelatedExternalId.SanitizeLogValue(), ReadError(allocated).SanitizeLogValue());
        }

        return created;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Xero voids an authorised invoice when its status is set to <c>VOIDED</c>. It refuses an invoice with payments
    /// applied, which a person then reverses at Xero; an invoice voided or deleted already counts as voided.
    /// </remarks>
    public async Task<AccountingCallResult> VoidInvoiceAsync(string externalId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(externalId);

        var body = new JsonObject
        {
            ["Invoices"] = new JsonArray(new JsonObject
            {
                ["InvoiceID"] = externalId,
                ["Status"] = "VOIDED",
            }),
        };

        var voided = await SendAsync(HttpMethod.Post, $"Invoices/{Uri.EscapeDataString(externalId)}", idempotencyKey, body, cancellationToken);

        if (voided.Succeeded || voided.StatusCode == HttpStatusCode.NotFound)
        {
            return AccountingCallResult.Success(externalId);
        }

        if (!voided.CanRetry)
        {
            var invoice = await GetAsync($"Invoices/{Uri.EscapeDataString(externalId)}", cancellationToken);

            if (invoice.Body?["Invoices"]?.AsArray().FirstOrDefault()?["Status"]?.GetValue<string>() is "VOIDED" or "DELETED")
            {
                return AccountingCallResult.Success(externalId);
            }
        }

        return AccountingCallResult.Failure(ReadError(voided), voided.CanRetry);
    }

    /// <inheritdoc/>
    public Task<AccountingCallResult> CreateJournalAsync(AccountingJournal journal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(journal);

        return CreateAsync("ManualJournals", "ManualJournalID", journal.IdempotencyKey, BuildJournal(journal), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<AccountingPaymentsResult> GetPaymentsAsync(AccountingWebhookChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (string.Equals(change.Kind, AccountingSyncConstants.ChangeKinds.Payment, StringComparison.Ordinal))
        {
            var payment = await GetAsync($"Payments/{Uri.EscapeDataString(change.ExternalId)}", cancellationToken);

            if (payment.StatusCode == HttpStatusCode.NotFound)
            {
                return AccountingPaymentsResult.Success([]);
            }

            return payment.Error is not null
                ? AccountingPaymentsResult.Failure(payment.Error, payment.CanRetry)
                : AccountingPaymentsResult.Success((payment.Body?["Payments"]?.AsArray() ?? []).Where(item => item is not null).Select(ReadPayment).ToList());
        }

        var invoice = await GetAsync($"Invoices/{Uri.EscapeDataString(change.ExternalId)}", cancellationToken);

        if (invoice.StatusCode == HttpStatusCode.NotFound)
        {
            return AccountingPaymentsResult.Success([]);
        }

        if (invoice.Error is not null)
        {
            return AccountingPaymentsResult.Failure(invoice.Error, invoice.CanRetry);
        }

        return AccountingPaymentsResult.Success(ReadInvoicePayments(invoice.Body?["Invoices"]?.AsArray().FirstOrDefault()));
    }

    /// <inheritdoc/>
    public IReadOnlyList<AccountingWebhookChange> ReadWebhook(string body)
    {
        var root = AccountingApiClient.Parse(body);
        var tenantId = _siteService.GetSiteSettings().GetOrCreate<AccountingSyncSettings>().CompanyId?.Trim();
        var changes = new List<AccountingWebhookChange>();

        foreach (var item in root?["events"]?.AsArray() ?? [])
        {
            // One app's webhook carries every organisation it is connected to; only the site's organisation counts.
            if (item is null || !string.Equals(item["tenantId"]?.GetValue<string>(), tenantId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(item["eventCategory"]?.GetValue<string>(), "INVOICE", StringComparison.Ordinal) && item["resourceId"]?.GetValue<string>() is { Length: > 0 } invoiceId)
            {
                var eventDateUtc = item["eventDateUtc"]?.GetValue<string>();

                changes.Add(new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Invoice, invoiceId, eventDateUtc) { OccurredUtc = AccountingWebhookTimes.Parse(eventDateUtc) });
            }
        }

        return changes;
    }

    /// <summary>
    /// Builds the body of an invoice (ACCREC) or a credit note (ACCRECCREDIT), authorised and net of tax. A line goes to
    /// the deferred revenue account when it is deferred, else to the revenue account when one is chosen, else to its
    /// item's sales account.
    /// </summary>
    internal static JsonObject BuildDocument(AccountingDocument document, bool isCredit, AccountingSyncSettings settings)
    {
        var lines = new JsonArray();

        foreach (var line in document.Lines)
        {
            var quantity = line.Quantity == 0m ? 1m : line.Quantity;
            var item = new JsonObject
            {
                ["Description"] = Truncate(string.IsNullOrWhiteSpace(line.Description) ? "-" : line.Description, 4000),
                ["Quantity"] = quantity,
                ["UnitAmount"] = Math.Round(line.Amount / quantity, 4, MidpointRounding.AwayFromZero),
                ["LineAmount"] = line.Amount,
                ["ItemCode"] = line.ItemExternalId,
            };

            var account = line.Deferred ? settings?.DeferredRevenueAccountId : settings?.RevenueAccountId;

            if (!string.IsNullOrWhiteSpace(account))
            {
                item["AccountCode"] = account.Trim();
            }

            if (!string.IsNullOrEmpty(line.TaxCodeExternalId))
            {
                item["TaxType"] = line.TaxCodeExternalId;
                item["TaxAmount"] = line.TaxAmount;
            }

            lines.Add(item);
        }

        var body = new JsonObject
        {
            ["Type"] = isCredit ? "ACCRECCREDIT" : "ACCREC",
            ["Contact"] = new JsonObject { ["ContactID"] = document.CustomerExternalId },
            [isCredit ? "CreditNoteNumber" : "InvoiceNumber"] = Truncate(document.Number, 255),
            ["Date"] = Date(document.IssueDate),
            ["CurrencyCode"] = document.Currency?.ToUpperInvariant(),
            ["LineAmountTypes"] = "Exclusive",
            ["Status"] = "AUTHORISED",
            ["Reference"] = Truncate(document.Memo, 255),
            ["LineItems"] = lines,
        };

        if (!isCredit && document.DueDate is { } dueDate)
        {
            body["DueDate"] = Date(dueDate);
        }

        return body;
    }

    /// <summary>
    /// Builds the body of a posted manual journal: the amount debited to one account and credited to the other.
    /// </summary>
    internal static JsonObject BuildJournal(AccountingJournal journal)
        => new()
        {
            ["Narration"] = Truncate(string.IsNullOrWhiteSpace(journal.Memo) ? journal.LocalId : journal.Memo, 4000),
            ["Date"] = Date(journal.Date),
            ["Status"] = "POSTED",
            ["LineAmountTypes"] = "NoTax",
            ["JournalLines"] = new JsonArray(
                new JsonObject { ["LineAmount"] = journal.Amount, ["AccountCode"] = journal.DebitAccountExternalId, ["Description"] = Truncate(journal.Memo, 4000) },
                new JsonObject { ["LineAmount"] = -journal.Amount, ["AccountCode"] = journal.CreditAccountExternalId, ["Description"] = Truncate(journal.Memo, 4000) }),
        };

    /// <summary>
    /// Reads a payment of the Payments endpoint: one payment applies to one invoice.
    /// </summary>
    internal static AccountingPayment ReadPayment(JsonNode payment)
    {
        var result = new AccountingPayment
        {
            ExternalId = payment["PaymentID"]?.GetValue<string>(),
            Currency = payment["Invoice"]?["CurrencyCode"]?.GetValue<string>(),
            Reference = payment["Reference"]?.GetValue<string>(),
            ReceivedDate = ReadDate(payment["Date"]?.GetValue<string>()),
            Voided = string.Equals(payment["Status"]?.GetValue<string>(), "DELETED", StringComparison.Ordinal),
        };

        if (payment["Invoice"]?["InvoiceID"]?.GetValue<string>() is { Length: > 0 } invoiceId)
        {
            result.Applications.Add(new AccountingPaymentApplication(invoiceId, payment["Amount"]?.GetValue<decimal>() ?? 0m));
        }

        return result;
    }

    /// <summary>
    /// Reads the payments of an invoice: a deleted payment is no longer on it.
    /// </summary>
    internal static IReadOnlyList<AccountingPayment> ReadInvoicePayments(JsonNode invoice)
    {
        if (invoice is null || !string.Equals(invoice["Type"]?.GetValue<string>(), "ACCREC", StringComparison.Ordinal))
        {
            return [];
        }

        var invoiceId = invoice["InvoiceID"]?.GetValue<string>();
        var currency = invoice["CurrencyCode"]?.GetValue<string>();
        var payments = new List<AccountingPayment>();

        foreach (var payment in invoice["Payments"]?.AsArray() ?? [])
        {
            if (payment?["PaymentID"]?.GetValue<string>() is not { Length: > 0 } paymentId)
            {
                continue;
            }

            payments.Add(new AccountingPayment
            {
                ExternalId = paymentId,
                Currency = currency,
                Reference = payment["Reference"]?.GetValue<string>(),
                ReceivedDate = ReadDate(payment["Date"]?.GetValue<string>()),
                Applications = { new AccountingPaymentApplication(invoiceId, payment["Amount"]?.GetValue<decimal>() ?? 0m) },
            });
        }

        return payments;
    }

    /// <summary>
    /// Reads a date of the API: <c>/Date(1763251200000+0000)/</c>, or an ISO date.
    /// </summary>
    internal static DateOnly? ReadDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var match = MicrosoftDateRegex().Match(value);

        if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var milliseconds))
        {
            return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime);
        }

        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? DateOnly.FromDateTime(date)
            : null;
    }

    /// <summary>
    /// Reads the error of a refused call: the validation errors, else the message.
    /// </summary>
    internal static string ReadError(AccountingApiResponse response)
    {
        var body = response.Body;
        var messages = new List<string>();

        foreach (var element in body?["Elements"]?.AsArray() ?? [])
        {
            foreach (var error in element?["ValidationErrors"]?.AsArray() ?? [])
            {
                if (error?["Message"]?.GetValue<string>() is { Length: > 0 } message)
                {
                    messages.Add(message);
                }
            }
        }

        if (messages.Count == 0 && body?["Message"] is JsonValue text && text.TryGetValue<string>(out var single))
        {
            messages.Add(single);
        }

        if (messages.Count == 0 && body?["Detail"] is JsonValue detail && detail.TryGetValue<string>(out var detailText))
        {
            messages.Add(detailText);
        }

        return messages.Count == 0
            ? response.Error
            : $"Xero refused the call ({(int)response.StatusCode}): {string.Join(" ", messages.Distinct(StringComparer.Ordinal))}";
    }

    /// <summary>
    /// Returns why a document can't go to Xero as it is: a line that carries tax with no Xero tax rate mapped to its tax
    /// category.
    /// </summary>
    internal static string FindUnmappedTax(AccountingDocument document)
    {
        var line = document.Lines.FirstOrDefault(line => line.TaxAmount != 0m && string.IsNullOrEmpty(line.TaxCodeExternalId));

        return line is null
            ? null
            : $"The line '{line.Description}' of {document.Number} carries tax, but its tax category has no Xero tax rate: map the tax category to a tax rate under Accounting > Mappings, then retry.";
    }

    private async Task<AccountingCallResult> CreateAsync(string resource, string idName, string idempotencyKey, JsonObject record, CancellationToken cancellationToken)
        => (await CreateRecordAsync(resource, idName, idempotencyKey, record, cancellationToken)).Result;

    private async Task<(AccountingCallResult Result, decimal? Total)> CreateRecordAsync(string resource, string idName, string idempotencyKey, JsonObject record, CancellationToken cancellationToken)
    {
        var body = new JsonObject { [resource] = new JsonArray(record) };
        var response = await SendAsync(HttpMethod.Post, resource, idempotencyKey, body, cancellationToken);

        if (!response.Succeeded)
        {
            return (AccountingCallResult.Failure(ReadError(response), response.CanRetry), null);
        }

        var created = response.Body?[resource]?.AsArray().FirstOrDefault();
        var id = created?[idName]?.GetValue<string>();

        if (string.IsNullOrEmpty(id))
        {
            return (AccountingCallResult.Failure($"Xero answered without the record's {idName}.", canRetry: true), null);
        }

        var total = created["Total"] is JsonValue value && value.TryGetValue<decimal>(out var amount) ? amount : (decimal?)null;

        return (AccountingCallResult.Success(id, created["InvoiceNumber"]?.GetValue<string>() ?? created["CreditNoteNumber"]?.GetValue<string>() ?? created[NameField]?.GetValue<string>()), total);
    }

    private async Task<AccountingApiResponse> SendAsync(HttpMethod method, string path, string idempotencyKey, JsonObject body, CancellationToken cancellationToken)
    {
        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return new AccountingApiResponse { Error = error, CanRetry = true };
        }

        return await _api.SendAsync(HttpClientName, connection, () =>
        {
            var request = new HttpRequestMessage(method, $"{connection.BaseUrl}/{path}") { Content = JsonContent.Create(body) };

            request.Headers.Add("xero-tenant-id", connection.CompanyId);
            request.Headers.Add("Idempotency-Key", Truncate(idempotencyKey, 128));

            return request;
        }, cancellationToken);
    }

    private async Task<(JsonNode Body, string Error, bool CanRetry, HttpStatusCode StatusCode)> GetAsync(string path, CancellationToken cancellationToken)
    {
        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return (null, error, true, 0);
        }

        var response = await _api.SendAsync(HttpClientName, connection, () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{connection.BaseUrl}/{path}");

            request.Headers.Add("xero-tenant-id", connection.CompanyId);

            return request;
        }, cancellationToken);

        return response.Succeeded || response.StatusCode == HttpStatusCode.NotFound
            ? (response.Body, null, false, response.StatusCode)
            : (null, ReadError(response), response.CanRetry, response.StatusCode);
    }

    private static string Key(string kind, string localId)
        => $"{kind}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(localId ?? string.Empty)))[..40]}";

    // A where filter takes a quote escaped with a backslash.
    private static string Escape(string value)
        => value?.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string Date(DateOnly date)
        => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Truncate(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];

    [GeneratedRegex(@"/Date\((-?\d+)([+-]\d{4})?\)/", RegexOptions.CultureInvariant)]
    private static partial Regex MicrosoftDateRegex();
}
