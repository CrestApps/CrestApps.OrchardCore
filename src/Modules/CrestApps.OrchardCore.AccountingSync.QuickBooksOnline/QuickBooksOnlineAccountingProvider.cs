using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AccountingSync.Core.Providers;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.QuickBooksOnline;

/// <summary>
/// The QuickBooks Online provider, on the QuickBooks Online Accounting API (v3). Every create carries the sync's key as
/// the <c>requestid</c> parameter, which QuickBooks Online answers once per company: a create sent again after a lost
/// answer gives back the record made the first time. Webhooks are signed with the app's verifier token (header
/// <c>intuit-signature</c>, HMAC-SHA256 in Base64) and name the changed payments and invoices of a company.
/// </summary>
public sealed class QuickBooksOnlineAccountingProvider : IAccountingProvider, IAccountingRecordSearch
{
    /// <summary>
    /// The technical name of the provider.
    /// </summary>
    public const string TechnicalName = "QuickBooksOnline";

    /// <summary>
    /// The name of the egress guarded HTTP client.
    /// </summary>
    public const string HttpClientName = "CrestApps.AccountingSync.QuickBooksOnline";

    /// <summary>
    /// The API address used when the Data Connection names none. A sandbox company uses
    /// <c>https://sandbox-quickbooks.api.intuit.com</c>.
    /// </summary>
    public const string DefaultBaseUrl = "https://quickbooks.api.intuit.com";

    /// <summary>
    /// The token address used when the Data Connection names none.
    /// </summary>
    public const string DefaultTokenUrl = "https://oauth.platform.intuit.com/oauth2/v1/tokens/bearer";

    /// <summary>
    /// The API minor version the requests are written for.
    /// </summary>
    public const string MinorVersion = "75";

    // The API's field names, which happen to match property names of this class.
    private const string NameField = "Name";
    private const string DisplayNameField = "DisplayName";

    // "Object Not Found": the record was deleted.
    private const string ObjectNotFoundCode = "610";

    private readonly AccountingApiClient _api;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuickBooksOnlineAccountingProvider"/> class.
    /// </summary>
    /// <param name="api">The API client.</param>
    /// <param name="siteService">The site service.</param>
    public QuickBooksOnlineAccountingProvider(AccountingApiClient api, ISiteService siteService)
    {
        _api = api;
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public string Name => TechnicalName;

    /// <inheritdoc/>
    public string DisplayName => "QuickBooks Online";

    /// <inheritdoc/>
    public string WebhookSignatureHeader => "intuit-signature";

    /// <inheritdoc/>
    public string WebhookSignatureScheme => AccountingSyncConstants.HmacSha256Base64Scheme;

    /// <inheritdoc/>
    public async Task<string> GetNotReadyReasonAsync(CancellationToken cancellationToken = default)
        => (await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken)).Error;

    /// <inheritdoc/>
    public async Task<AccountingCallResult> FindOrCreateCustomerAsync(AccountingCustomer customer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);

        var name = Truncate(customer.Name, 100);
        var found = await QueryAsync("Customer", $"select Id, DisplayName from Customer where DisplayName = '{Escape(name)}'", cancellationToken);

        if (found.Error is not null)
        {
            return found.Error;
        }

        if (found.Rows.Count > 0 && found.Rows[0] is { } existing)
        {
            return AccountingCallResult.Success(existing["Id"]?.GetValue<string>(), name);
        }

        var body = new JsonObject
        {
            [DisplayNameField] = name,
        };

        if (!string.IsNullOrWhiteSpace(customer.Email))
        {
            body["PrimaryEmailAddr"] = new JsonObject { ["Address"] = customer.Email.Trim() };
        }

        if (!string.IsNullOrWhiteSpace(customer.Currency))
        {
            body["CurrencyRef"] = new JsonObject { ["value"] = customer.Currency.ToUpperInvariant() };
        }

        return await CreateAsync("customer", "Customer", RequestId("customer", customer.LocalId), body, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AccountingRecordOption>> SearchAsync(string kind, string query, int count, CancellationToken cancellationToken = default)
    {
        var (entityName, field) = kind switch
        {
            AccountingSyncConstants.MappingKinds.Customer => ("Customer", DisplayNameField),
            AccountingSyncConstants.MappingKinds.Item => ("Item", NameField),
            AccountingSyncConstants.MappingKinds.TaxCode => ("TaxCode", NameField),
            _ => (null, null),
        };

        if (entityName is null)
        {
            return [];
        }

        var where = string.IsNullOrWhiteSpace(query) ? string.Empty : $" where {field} like '%{Escape(query.Trim())}%'";
        var found = await QueryAsync(entityName, $"select Id, {field} from {entityName}{where} orderby {field} maxresults {Math.Clamp(count, 1, 100)}", cancellationToken);

        return found.Error is not null
            ? []
            : [.. found.Rows
                .Select(row => new AccountingRecordOption(row["Id"]?.GetValue<string>(), row[field]?.GetValue<string>()))
                .Where(option => !string.IsNullOrEmpty(option.Id))];
    }

    /// <inheritdoc/>
    public async Task<AccountingCallResult> FindOrCreateItemAsync(AccountingItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        // An item's name can't hold a colon: QuickBooks Online uses it for sub-items.
        var name = Truncate(item.Name?.Replace(':', '-'), 100);
        var found = await QueryAsync("Item", $"select Id, Name from Item where Name = '{Escape(name)}'", cancellationToken);

        if (found.Error is not null)
        {
            return found.Error;
        }

        if (found.Rows.Count > 0 && found.Rows[0] is { } existing)
        {
            return AccountingCallResult.Success(existing["Id"]?.GetValue<string>(), name);
        }

        var settings = await _siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (string.IsNullOrWhiteSpace(settings.RevenueAccountId))
        {
            return AccountingCallResult.Failure($"QuickBooks Online has no item named '{name}', and a new item needs an income account: map the product to an item, or choose the revenue account in the accounting settings.", canRetry: false);
        }

        var body = new JsonObject
        {
            [NameField] = name,
            ["Type"] = "Service",
            ["IncomeAccountRef"] = new JsonObject { ["value"] = settings.RevenueAccountId.Trim() },
        };

        if (!string.IsNullOrWhiteSpace(item.Sku))
        {
            body["Sku"] = Truncate(item.Sku, 100);
        }

        return await CreateAsync("item", "Item", RequestId("item", item.LocalId), body, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<AccountingCallResult> CreateDocumentAsync(AccountingDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var isCredit = string.Equals(document.Kind, AccountingSyncConstants.EntryKinds.CreditNote, StringComparison.Ordinal);
        var body = BuildDocument(document, isCredit);

        return isCredit
            ? CreateAsync("creditmemo", "CreditMemo", document.IdempotencyKey, body, cancellationToken)
            : CreateAsync("invoice", "Invoice", document.IdempotencyKey, body, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// QuickBooks Online voids an invoice with <c>operation=void</c> and the invoice's current <c>SyncToken</c>, read
    /// first. An invoice deleted at QuickBooks Online no longer counts, so it needs no void.
    /// </remarks>
    public async Task<AccountingCallResult> VoidInvoiceAsync(string externalId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(externalId);

        var invoice = await ReadAsync("invoice", externalId, cancellationToken);

        if (invoice.Error is not null)
        {
            return AccountingCallResult.Failure(invoice.Error.Error, invoice.Error.CanRetry);
        }

        if (invoice.Record is null)
        {
            return AccountingCallResult.Success(externalId);
        }

        var body = new JsonObject
        {
            ["Id"] = externalId,
            ["SyncToken"] = invoice.Record["SyncToken"]?.GetValue<string>() ?? "0",
        };

        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return AccountingCallResult.Failure(error, canRetry: true);
        }

        var url = $"{CompanyUrl(connection)}/invoice?operation=void&minorversion={MinorVersion}&requestid={Uri.EscapeDataString(Truncate(idempotencyKey, 50))}";
        var response = await _api.SendAsync(HttpClientName, connection, () => new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) }, cancellationToken);

        return response.Succeeded
            ? AccountingCallResult.Success(externalId, response.Body?["Invoice"]?["DocNumber"]?.GetValue<string>())
            : AccountingCallResult.Failure(ReadFault(response), response.CanRetry);
    }

    /// <inheritdoc/>
    public Task<AccountingCallResult> CreateJournalAsync(AccountingJournal journal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(journal);

        return CreateAsync("journalentry", "JournalEntry", journal.IdempotencyKey, BuildJournal(journal), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<AccountingPaymentsResult> GetPaymentsAsync(AccountingWebhookChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (string.Equals(change.Kind, AccountingSyncConstants.ChangeKinds.Payment, StringComparison.Ordinal))
        {
            var read = await ReadAsync("payment", change.ExternalId, cancellationToken);

            return read.Error is not null
                ? read.Error
                : AccountingPaymentsResult.Success(read.Record is null ? [] : [ReadPayment(read.Record)]);
        }

        // An invoice changed: read the payments linked to it.
        var invoice = await ReadAsync("invoice", change.ExternalId, cancellationToken);

        if (invoice.Error is not null)
        {
            return invoice.Error;
        }

        var payments = new List<AccountingPayment>();

        foreach (var linked in invoice.Record?["LinkedTxn"]?.AsArray() ?? [])
        {
            if (!string.Equals(linked?["TxnType"]?.GetValue<string>(), "Payment", StringComparison.Ordinal) || linked["TxnId"]?.GetValue<string>() is not { Length: > 0 } paymentId)
            {
                continue;
            }

            var payment = await ReadAsync("payment", paymentId, cancellationToken);

            if (payment.Error is not null)
            {
                return payment.Error;
            }

            if (payment.Record is not null)
            {
                payments.Add(ReadPayment(payment.Record));
            }
        }

        return AccountingPaymentsResult.Success(payments);
    }

    /// <inheritdoc/>
    public IReadOnlyList<AccountingWebhookChange> ReadWebhook(string body)
    {
        var root = AccountingApiClient.Parse(body);
        var companyId = _siteService.GetSiteSettings().GetOrCreate<AccountingSyncSettings>().CompanyId?.Trim();
        var changes = new List<AccountingWebhookChange>();

        foreach (var notification in root?["eventNotifications"]?.AsArray() ?? [])
        {
            // One app's webhook carries every company it is connected to; only the site's company counts.
            if (!string.Equals(notification?["realmId"]?.GetValue<string>(), companyId, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var entity in notification["dataChangeEvent"]?["entities"]?.AsArray() ?? [])
            {
                var name = entity?["name"]?.GetValue<string>();
                var operation = entity?["operation"]?.GetValue<string>();
                var id = entity?["id"]?.GetValue<string>();

                // A payment voided or deleted counts too: when it was recorded here, a person has to be told.
                var kind = (name, operation) switch
                {
                    ("Payment", "Create" or "Update" or "Void" or "Delete") => AccountingSyncConstants.ChangeKinds.Payment,
                    ("Invoice", "Create" or "Update") => AccountingSyncConstants.ChangeKinds.Invoice,
                    _ => null,
                };

                if (kind is not null && !string.IsNullOrEmpty(id))
                {
                    var lastUpdated = entity["lastUpdated"]?.GetValue<string>();

                    changes.Add(new AccountingWebhookChange(kind, id, lastUpdated ?? operation) { OccurredUtc = AccountingWebhookTimes.Parse(lastUpdated) });
                }
            }
        }

        return changes;
    }

    /// <summary>
    /// Builds the body of an invoice or a credit memo. Amounts are net of tax; the tax the site worked out is sent as the
    /// document's total tax.
    /// </summary>
    internal static JsonObject BuildDocument(AccountingDocument document, bool isCredit)
    {
        var lines = new JsonArray();

        foreach (var line in document.Lines)
        {
            var quantity = line.Quantity == 0m ? 1m : line.Quantity;
            var detail = new JsonObject
            {
                ["ItemRef"] = new JsonObject { ["value"] = line.ItemExternalId },
                ["Qty"] = quantity,

                // QuickBooks Online checks the amount is the quantity times the unit price.
                ["UnitPrice"] = Math.Round(line.Amount / quantity, 7, MidpointRounding.AwayFromZero),
            };

            if (!string.IsNullOrEmpty(line.TaxCodeExternalId))
            {
                detail["TaxCodeRef"] = new JsonObject { ["value"] = line.TaxCodeExternalId };
            }

            if (line.ServiceStart is { } serviceDate)
            {
                detail["ServiceDate"] = Date(serviceDate);
            }

            lines.Add(new JsonObject
            {
                ["DetailType"] = "SalesItemLineDetail",
                ["Amount"] = line.Amount,
                ["Description"] = Truncate(line.Description, 4000),
                ["SalesItemLineDetail"] = detail,
            });
        }

        var body = new JsonObject
        {
            ["DocNumber"] = Truncate(document.Number, 21),
            ["TxnDate"] = Date(document.IssueDate),
            ["CustomerRef"] = new JsonObject { ["value"] = document.CustomerExternalId },
            ["CurrencyRef"] = new JsonObject { ["value"] = document.Currency?.ToUpperInvariant() },
            ["Line"] = lines,
            ["PrivateNote"] = Truncate(document.Memo, 4000),
        };

        if (document.TaxTotal != 0m)
        {
            body["TxnTaxDetail"] = new JsonObject { ["TotalTax"] = document.TaxTotal };
        }

        if (!isCredit && document.DueDate is { } dueDate)
        {
            body["DueDate"] = Date(dueDate);
        }

        if (isCredit && !string.IsNullOrEmpty(document.RelatedExternalId))
        {
            // A credit memo isn't linked to an invoice in QuickBooks Online; the invoice is named in its note.
            body["PrivateNote"] = Truncate($"{document.Memo} Credits QuickBooks Online invoice {document.RelatedExternalId}.".Trim(), 4000);
        }

        return body;
    }

    /// <summary>
    /// Builds the body of a journal entry: a debit and a credit of the amount.
    /// </summary>
    internal static JsonObject BuildJournal(AccountingJournal journal)
    {
        JsonObject Line(string postingType, string accountId)
        {
            var detail = new JsonObject
            {
                ["PostingType"] = postingType,
                ["AccountRef"] = new JsonObject { ["value"] = accountId },
            };

            if (!string.IsNullOrEmpty(journal.CustomerExternalId))
            {
                detail["Entity"] = new JsonObject
                {
                    ["Type"] = "Customer",
                    ["EntityRef"] = new JsonObject { ["value"] = journal.CustomerExternalId },
                };
            }

            return new JsonObject
            {
                ["DetailType"] = "JournalEntryLineDetail",
                ["Amount"] = journal.Amount,
                ["Description"] = Truncate(journal.Memo, 4000),
                ["JournalEntryLineDetail"] = detail,
            };
        }

        return new JsonObject
        {
            ["TxnDate"] = Date(journal.Date),
            ["CurrencyRef"] = new JsonObject { ["value"] = journal.Currency?.ToUpperInvariant() },
            ["PrivateNote"] = Truncate(journal.Memo, 4000),
            ["Line"] = new JsonArray(Line("Debit", journal.DebitAccountExternalId), Line("Credit", journal.CreditAccountExternalId)),
        };
    }

    /// <summary>
    /// Reads a payment and the money it applied to invoices. QuickBooks Online applies a credit memo through a payment
    /// too: its lines link the invoices at the amount taken off them, and the credit memos at the amount used, with only
    /// the difference received as money (a credit memo applied on its own makes a payment of zero). Only that money is a
    /// payment, so the credit used is taken off the invoice lines, in their order; the credit itself reached the site as
    /// the credit note it was exported from.
    /// </summary>
    internal static AccountingPayment ReadPayment(JsonNode payment)
    {
        var result = new AccountingPayment
        {
            ExternalId = payment["Id"]?.GetValue<string>(),
            Currency = payment["CurrencyRef"]?["value"]?.GetValue<string>(),
            Reference = payment["PaymentRefNum"]?.GetValue<string>(),
            Method = payment["PaymentMethodRef"]?["name"]?.GetValue<string>(),
            ReceivedDate = DateOnly.TryParseExact(payment["TxnDate"]?.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
        };

        var invoiceLines = new List<(string InvoiceId, decimal Amount)>();
        var credit = 0m;
        var linkedAnything = false;

        foreach (var line in payment["Line"]?.AsArray() ?? [])
        {
            var amount = line?["Amount"]?.GetValue<decimal>() ?? 0m;

            foreach (var linked in line?["LinkedTxn"]?.AsArray() ?? [])
            {
                var type = linked?["TxnType"]?.GetValue<string>();

                if (string.Equals(type, "Invoice", StringComparison.Ordinal) && linked["TxnId"]?.GetValue<string>() is { Length: > 0 } invoiceId)
                {
                    invoiceLines.Add((invoiceId, amount));
                    linkedAnything = true;
                }
                else if (string.Equals(type, "CreditMemo", StringComparison.Ordinal))
                {
                    credit += amount;
                    linkedAnything = true;
                }
            }
        }

        foreach (var (invoiceId, amount) in invoiceLines)
        {
            var used = Math.Min(Math.Max(credit, 0m), amount);

            credit -= used;

            if (amount - used > 0m)
            {
                result.Applications.Add(new AccountingPaymentApplication(invoiceId, amount - used));
            }
        }

        // A voided payment keeps its record with nothing linked and a zero total.
        result.Voided = (payment["TotalAmt"]?.GetValue<decimal>() ?? 0m) == 0m && !linkedAnything;

        return result;
    }

    /// <summary>
    /// Reads the error of a refused call: the first error of the fault, with its code.
    /// </summary>
    internal static string ReadFault(AccountingApiResponse response)
    {
        var error = response.Body?["Fault"]?["Error"]?.AsArray().FirstOrDefault();

        if (error is null)
        {
            return response.Error;
        }

        var message = error["Message"]?.GetValue<string>();
        var detail = error["Detail"]?.GetValue<string>();
        var code = error["code"]?.GetValue<string>();

        return $"QuickBooks Online refused the call ({(int)response.StatusCode}{(string.IsNullOrEmpty(code) ? string.Empty : ", error " + code)}): {message}{(string.IsNullOrEmpty(detail) || string.Equals(detail, message, StringComparison.Ordinal) ? string.Empty : " " + detail)}";
    }

    // QuickBooks Online answers the read of a deleted record with a validation fault, not with 404.
    private static bool IsDeletedFault(AccountingApiResponse response)
        => string.Equals(response.Body?["Fault"]?["Error"]?.AsArray().FirstOrDefault()?["code"]?.GetValue<string>(), ObjectNotFoundCode, StringComparison.Ordinal);

    private async Task<AccountingCallResult> CreateAsync(string resource, string entityName, string requestId, JsonObject body, CancellationToken cancellationToken)
    {
        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return AccountingCallResult.Failure(error, canRetry: true);
        }

        var url = $"{CompanyUrl(connection)}/{resource}?minorversion={MinorVersion}&requestid={Uri.EscapeDataString(Truncate(requestId, 50))}";
        var response = await _api.SendAsync(HttpClientName, connection, () => new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) }, cancellationToken);

        if (!response.Succeeded)
        {
            return AccountingCallResult.Failure(ReadFault(response), response.CanRetry);
        }

        var created = response.Body?[entityName];
        var id = created?["Id"]?.GetValue<string>();

        return string.IsNullOrEmpty(id)
            ? AccountingCallResult.Failure($"QuickBooks Online answered without the {entityName}'s id.", canRetry: true)
            : AccountingCallResult.Success(id, created["DocNumber"]?.GetValue<string>() ?? created[DisplayNameField]?.GetValue<string>() ?? created[NameField]?.GetValue<string>());
    }

    private async Task<(JsonNode Record, AccountingPaymentsResult Error)> ReadAsync(string resource, string id, CancellationToken cancellationToken)
    {
        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return (null, AccountingPaymentsResult.Failure(error, canRetry: true));
        }

        var url = $"{CompanyUrl(connection)}/{resource}/{Uri.EscapeDataString(id)}?minorversion={MinorVersion}";
        var response = await _api.SendAsync(HttpClientName, connection, () => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound || (!response.Succeeded && IsDeletedFault(response)))
        {
            return (null, null);
        }

        if (!response.Succeeded)
        {
            return (null, AccountingPaymentsResult.Failure(ReadFault(response), response.CanRetry));
        }

        var entityName = resource == "payment" ? "Payment" : "Invoice";

        return (response.Body?[entityName], null);
    }

    private async Task<(IReadOnlyList<JsonNode> Rows, AccountingCallResult Error)> QueryAsync(string entityName, string query, CancellationToken cancellationToken)
    {
        var (connection, error) = await _api.GetConnectionAsync(DefaultBaseUrl, DefaultTokenUrl, cancellationToken);

        if (connection is null)
        {
            return ([], AccountingCallResult.Failure(error, canRetry: true));
        }

        var url = $"{CompanyUrl(connection)}/query?minorversion={MinorVersion}&query={Uri.EscapeDataString(query)}";
        var response = await _api.SendAsync(HttpClientName, connection, () => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);

        if (!response.Succeeded)
        {
            return ([], AccountingCallResult.Failure(ReadFault(response), response.CanRetry));
        }

        return ((response.Body?["QueryResponse"]?[entityName]?.AsArray() ?? []).Where(row => row is not null).ToList(), null);
    }

    private static string CompanyUrl(AccountingApiConnection connection)
        => $"{connection.BaseUrl}/v3/company/{Uri.EscapeDataString(connection.CompanyId)}";

    private static string RequestId(string kind, string localId)
        => $"{kind}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(localId ?? string.Empty)))[..40]}";

    // The query language takes a quote escaped with a backslash.
    private static string Escape(string value)
        => value?.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);

    private static string Date(DateOnly date)
        => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Truncate(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];
}
