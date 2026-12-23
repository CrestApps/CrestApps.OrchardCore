using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// The rules that say whether an authorization covers a charge. Every rule must agree: what is missing or unknown says no.
/// The number of charges in the period is counted by the service.
/// </summary>
internal static class PaymentAuthorizationMatcher
{
    /// <summary>
    /// Gets whether a charge says enough to look for an authorization.
    /// </summary>
    /// <param name="charge">The charge.</param>
    /// <returns><see langword="true"/> when nothing is missing.</returns>
    public static bool IsComplete(PaymentAuthorizationQuery charge)
        => charge is not null
            && !charge.Payer.IsEmpty
            && !string.IsNullOrWhiteSpace(charge.Rail)
            && !string.IsNullOrWhiteSpace(charge.MethodReference)
            && !string.IsNullOrWhiteSpace(charge.Currency)
            && charge.Amount > 0;

    /// <summary>
    /// Gets whether an authorization covers a charge on a day.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="charge">The charge.</param>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Covers(PaymentAuthorization authorization, PaymentAuthorizationQuery charge, DateOnly today)
    {
        if (authorization?.Scope is not { } scope || !IsComplete(charge))
        {
            return false;
        }

        return authorization.GetStatus(today) == PaymentAuthorizationStatus.Active
            && IsSameParty(authorization.Payer, charge.Payer)
            && string.Equals(authorization.Rail, charge.Rail, StringComparison.Ordinal)
            && !string.IsNullOrEmpty(authorization.MethodReference)
            && string.Equals(authorization.MethodReference, charge.MethodReference, StringComparison.Ordinal)
            && !string.IsNullOrEmpty(scope.Currency)
            && string.Equals(scope.Currency, charge.Currency, StringComparison.OrdinalIgnoreCase)
            && charge.Amount <= scope.MaxAmount
            && scope.StartDate <= today
            && CoversSource(scope, charge.Sources);
    }

    /// <summary>
    /// Gets the period of an authorization a day falls in.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="day">The day.</param>
    /// <returns>The first and the last day of the period, or <see langword="null"/> when charges aren't limited in number.</returns>
    public static (DateOnly From, DateOnly To)? GetPeriod(PaymentAuthorizationScope scope, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(scope);

        switch (scope.Frequency)
        {
            case PaymentAuthorizationFrequency.Weekly:
                var week = MondayOf(day);

                return (week, week.AddDays(6));

            case PaymentAuthorizationFrequency.EveryTwoWeeks:
                var first = MondayOf(scope.StartDate);
                var weeks = (int)Math.Floor((day.DayNumber - first.DayNumber) / 14d);
                var start = first.AddDays(weeks * 14);

                return (start, start.AddDays(13));

            case PaymentAuthorizationFrequency.Monthly:
                var month = new DateOnly(day.Year, day.Month, 1);

                return (month, month.AddMonths(1).AddDays(-1));

            case PaymentAuthorizationFrequency.Quarterly:
                var quarter = new DateOnly(day.Year, ((day.Month - 1) / 3 * 3) + 1, 1);

                return (quarter, quarter.AddMonths(3).AddDays(-1));

            case PaymentAuthorizationFrequency.Yearly:
                return (new DateOnly(day.Year, 1, 1), new DateOnly(day.Year, 12, 31));

            case PaymentAuthorizationFrequency.AsNeeded:
                return null;

            default:
                // Once, and any value this version doesn't know: everything ever charged counts.
                return (DateOnly.MinValue, DateOnly.MaxValue);
        }
    }

    /// <summary>
    /// Gets how many charges one period allows: one at least, and never more than one for a single charge.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The number.</returns>
    public static int GetMaxCharges(PaymentAuthorizationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return scope.Frequency is PaymentAuthorizationFrequency.Once || !Enum.IsDefined(scope.Frequency)
            ? 1
            : Math.Max(1, scope.MaxChargesPerPeriod);
    }

    /// <summary>
    /// Puts the authorizations with the narrowest scope first, so a wide one stays free for charges only it covers.
    /// </summary>
    /// <param name="authorizations">The authorizations.</param>
    /// <returns>The authorizations in order.</returns>
    public static IEnumerable<PaymentAuthorization> InOrder(IEnumerable<PaymentAuthorization> authorizations)
        => authorizations
            .OrderBy(authorization => (int)authorization.Scope.SourceScope)
            .ThenBy(authorization => authorization.Scope.MaxAmount)
            .ThenBy(authorization => authorization.CreatedUtc)
            .ThenBy(authorization => authorization.ItemId, StringComparer.Ordinal);

    /// <summary>
    /// Gets whether two references are to the same party, whatever the case of their kind.
    /// </summary>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool IsSameParty(PartyRef first, PartyRef second)
        => !first.IsEmpty
            && string.Equals(first.Kind, second.Kind, StringComparison.OrdinalIgnoreCase)
            && string.Equals(first.Id, second.Id, StringComparison.Ordinal);

    private static bool CoversSource(PaymentAuthorizationScope scope, IReadOnlyList<RecordRef> sources)
        => scope.SourceScope switch
        {
            PaymentAuthorizationSourceScope.Any => true,
            PaymentAuthorizationSourceScope.Kind => !string.IsNullOrEmpty(scope.SourceKind)
                && sources?.Any(source => !source.IsEmpty && string.Equals(source.Kind, scope.SourceKind, StringComparison.Ordinal)) == true,
            PaymentAuthorizationSourceScope.Record => !scope.Source.IsEmpty && sources?.Contains(scope.Source) == true,
            _ => false,
        };

    /// <summary>
    /// Gets the first day of the week of a day. The periods of two weeks count from the one of the first day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The Monday.</returns>
    public static DateOnly MondayOf(DateOnly day)
        => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
