using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Says in words what an amendment changed of how an agreement is billed. None of it is an amount of money.
/// </summary>
internal sealed class AgreementBillingPartDescriber : IAgreementPartDescriber
{
    internal readonly IStringLocalizer S;

    public AgreementBillingPartDescriber(IStringLocalizer<AgreementBillingPartDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string PartName
        => nameof(AgreementBillingTerms);

    /// <inheritdoc/>
    /// <remarks>
    /// Collecting automatically is chosen by someone who may issue invoices, for one agreement of one account. A copy
    /// starts as any new agreement does, on the site's default.
    /// </remarks>
    public bool IsCopied
        => false;

    /// <inheritdoc/>
    public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var was = TermsOf(before);
        var now = TermsOf(after);
        var changes = new List<AgreementPartChange>();

        if (was.CollectionMode != now.CollectionMode)
        {
            changes.Add(new AgreementPartChange(S["Collected: {0} → {1}", NameOf(was.CollectionMode), NameOf(now.CollectionMode)].Value));
        }

        // Chosen again, for the account it got since. Which one isn't said: the change of the account says it.
        if (was.CollectionMode == AgreementCollectionMode.AutoPay && now.CollectionMode == was.CollectionMode && was.CollectionAccountId != now.CollectionAccountId)
        {
            changes.Add(new AgreementPartChange(S["Collected automatically from the new account"].Value));
        }

        if (was.BillFrom != now.BillFrom)
        {
            changes.Add(new AgreementPartChange(S["Billed from: {0} → {1}", NameOf(was.BillFrom), NameOf(now.BillFrom)].Value));
        }

        return Task.FromResult<IReadOnlyList<AgreementPartChange>>(changes);
    }

    private static AgreementBillingTerms TermsOf(Agreement agreement)
        => agreement.TryGet<AgreementBillingTerms>(out var terms) ? terms : new AgreementBillingTerms();

    private string NameOf(AgreementCollectionMode? mode)
        => mode switch
        {
            null => S["as in the settings"].Value,
            AgreementCollectionMode.AutoPay => S["automatically"].Value,
            _ => S["by hand"].Value,
        };

    private string NameOf(DateOnly? day)
        => day?.ToString("d", CultureInfo.CurrentCulture) ?? S["not set"].Value;
}
