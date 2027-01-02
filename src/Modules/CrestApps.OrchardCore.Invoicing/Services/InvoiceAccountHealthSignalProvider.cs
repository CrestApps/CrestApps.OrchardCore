using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The Invoicing signal of an account's health, for people who may view invoices: the share of its open invoices that
/// aren't overdue. An account with nothing to pay gives no signal.
/// </summary>
internal sealed class InvoiceAccountHealthSignalProvider : IAccountHealthSignalProvider
{
    public const string OverdueKey = "invoices.overdue";

    // The account's open invoices are read as one bounded page, as on its Invoices tab.
    private const int OpenLimit = 500;

    private readonly IInvoiceManager _invoices;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public InvoiceAccountHealthSignalProvider(
        IInvoiceManager invoices,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IStringLocalizer<InvoiceAccountHealthSignalProvider> stringLocalizer)
    {
        _invoices = invoices;
        _authorizationService = authorizationService;
        _localClock = localClock;
        S = stringLocalizer;
    }

    public IReadOnlyList<AccountHealthSignalDescriptor> Describe()
        => [new(OverdueKey, S["Invoices paid on time"])];

    public async Task<IReadOnlyList<AccountHealthSignal>> GetSignalsAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(viewer, InvoicingPermissions.ViewInvoices))
        {
            return [];
        }

        var open = (await _invoices.PageAsync(1, OpenLimit, new InvoiceQuery
        {
            BillTo = [new PartyRef(PartyKinds.Account, accountId)],
            OnlyBillTo = true,
            Status = InvoiceStatus.Open,
        }, cancellationToken)).Entries
            .Where(invoice => invoice.AmountDue > 0m)
            .ToList();

        if (open.Count == 0)
        {
            return [];
        }

        // An invoice is overdue the day after its due date, in the site's time zone.
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var overdue = open.Count(invoice => invoice.DueDate < today);

        return
        [
            new AccountHealthSignal(
                OverdueKey,
                S["Invoices paid on time"],
                (int)Math.Round(100m * (open.Count - overdue) / open.Count, MidpointRounding.AwayFromZero),
                S["{0} of {1} open invoices overdue", overdue, open.Count]),
        ];
    }
}
