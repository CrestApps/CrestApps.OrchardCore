using System.Globalization;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// Describes the calls that e-mail a statement or charge a late fee.
/// </summary>
internal sealed class CollectionsCallDescriber : IAIToolCallDescriber
{
    private readonly IInvoiceStatementService _statements;
    private readonly ILateFeeService _lateFees;
    private readonly IInvoiceManager _invoices;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionsCallDescriber"/> class.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="lateFees">The late fees.</param>
    /// <param name="invoices">The invoices.</param>
    /// <param name="localClock">The clock of the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CollectionsCallDescriber(
        IInvoiceStatementService statements,
        ILateFeeService lateFees,
        IInvoiceManager invoices,
        ILocalClock localClock,
        IStringLocalizer<CollectionsCallDescriber> stringLocalizer)
    {
        _statements = statements;
        _lateFees = lateFees;
        _invoices = invoices;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        => toolName == SendInvoiceStatementTool.TheName
            ? await DescribeStatementAsync(arguments, cancellationToken)
            : await DescribeLateFeeAsync(arguments, cancellationToken);

    private async Task<string> DescribeStatementAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (request, problem) = await InvoiceStatementToolBase.ReadRequestAsync(arguments, arguments.Services);

        if (problem is not null)
        {
            return null;
        }

        var statement = await _statements.BuildAsync(request, cancellationToken);
        var customer = InvoiceCallText.Customer(statement.Recipient ?? new DocumentParty { Party = request.Party });

        // A statement goes to the billing address alone, without the addresses that get a copy of invoices.
        var email = statement.Recipient?.Contact?.Email;

        if (string.IsNullOrWhiteSpace(email))
        {
            return S["This will be refused: {0} has no issued invoice with an e-mail address to send a statement to.", customer];
        }

        var balance = AIToolCallText.Money(statement.ClosingBalance, statement.Currency);

        return request.Kind == InvoiceStatementKind.Activity
            ? S["E-mail {0} at {1} a statement of {2} to {3}, with a balance of {4}.", customer, email, Date(request.From), Date(request.To), balance]
            : S["E-mail {0} at {1} a statement of the open invoices: {2} is owed.", customer, email, balance];
    }

    private async Task<string> DescribeLateFeeAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var key = AIModuleTools.ReadString(arguments, "invoice");

        if (await InvoiceCallText.FindAsync(_invoices, key, cancellationToken) is not { } invoice)
        {
            return S["This will be refused: no invoice has the number or id '{0}'.", key];
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var fees = await _lateFees.ListDueFeesAsync(invoice.ItemId, today, cancellationToken);

        return fees.Count == 0
            ? S["No late fee is due on invoice {0} now, so nothing will be charged.", invoice.Number]
            : S["Charge {0} a late fee of {1} before tax on invoice {2}, which still owes {3}.", InvoiceCallText.Customer(invoice.BillTo), AIToolCallText.Money(fees.Sum(fee => fee.Amount), invoice.Currency), invoice.Number, AIToolCallText.Money(fees[0].Owed, invoice.Currency)];
    }

    private static string Date(DateOnly? date)
        => date?.ToString("d", CultureInfo.CurrentCulture);
}
