using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Banking.Disbursements.Core.Services;

/// <summary>
/// The rules the disbursement pages and the AI tools share when they batch, settle or describe disbursements.
/// </summary>
public static class DisbursementBatchRules
{
    /// <summary>
    /// Chooses the day a new batch arrives when none is given: the payments' own day (such as a pay run's pay date), so
    /// nobody is paid early. A batch arrives on one day: of payments due on different days, the last of them, and never
    /// before tomorrow.
    /// </summary>
    /// <param name="disbursements">The disbursements to batch.</param>
    /// <param name="today">Today in the site's time zone.</param>
    /// <returns>The day, and whether the payments were due on different days.</returns>
    public static (DateOnly EffectiveDate, bool MixedDays) ChooseEffectiveDate(IEnumerable<Disbursement> disbursements, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(disbursements);

        var tomorrow = today.AddDays(1);
        var dates = disbursements.Select(disbursement => disbursement.EffectiveDate).OfType<DateOnly>().Distinct().ToList();

        if (dates.Count == 0)
        {
            return (tomorrow, false);
        }

        var last = dates.Max();

        return (last < tomorrow ? tomorrow : last, dates.Count > 1);
    }

    /// <summary>
    /// Names the payee of a disbursement paid into a bank account: the account's owner, named as the bank knows them
    /// unless a name was typed.
    /// </summary>
    /// <param name="destination">The payee's bank account.</param>
    /// <param name="typedName">The name typed for the payee, or <see langword="null"/>.</param>
    /// <returns>The payee and the name.</returns>
    public static (PartyRef Payee, string PayeeName) PayeeOf(BankAccount destination, string typedName)
    {
        ArgumentNullException.ThrowIfNull(destination);

        return (destination.Owner, string.IsNullOrWhiteSpace(typedName) ? destination.HolderName : typedName);
    }

    /// <summary>
    /// Finds the provider of a batch or a disbursement.
    /// </summary>
    /// <param name="service">The disbursement service.</param>
    /// <param name="providerName">The provider's name.</param>
    /// <returns>The provider, or <see langword="null"/> when it is not turned on.</returns>
    public static IDisbursementProvider FindProvider(IDisbursementService service, string providerName)
    {
        ArgumentNullException.ThrowIfNull(service);

        return string.IsNullOrEmpty(providerName)
            ? null
            : service.Providers.FirstOrDefault(provider => string.Equals(provider.Name, providerName, StringComparison.Ordinal));
    }

    /// <summary>
    /// Gets whether a batch is settled by its provider (from the provider's own events) and so never by hand.
    /// </summary>
    /// <param name="service">The disbursement service.</param>
    /// <param name="batch">The batch.</param>
    /// <returns><see langword="true"/> when its provider settles it.</returns>
    public static bool SettlesItself(IDisbursementService service, DisbursementBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        return FindProvider(service, batch.Provider)?.SettlesItself == true;
    }
}
