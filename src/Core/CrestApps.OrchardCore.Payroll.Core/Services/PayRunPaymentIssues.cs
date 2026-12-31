using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Says before a run is processed that the site has no way to make some of its payments.
/// </summary>
internal static class PayRunPaymentIssues
{
    /// <summary>
    /// Lists the people whose net pay can't be paid with the features that are on.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="statements">The run's statements.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>A warning for each person and way to pay.</returns>
    public static IEnumerable<PayRunIssue> Of(IServiceProvider services, IEnumerable<PayStatement> statements, IStringLocalizer S)
    {
        var methods = services.GetServices<IPayStatementPaymentMethod>().Select(method => method.Method).ToHashSet();

        // A deposit with no feature to make it is paid by check.
        return statements.SelectMany(statement => (statement.Payments ?? [])
            .Where(payment => payment.Amount > 0 && !methods.Contains(payment.Method) && !methods.Contains(NetPayMethod.Check))
            .Select(payment => payment.Method)
            .Distinct()
            .Select(method => new PayRunIssue { StaffMemberId = statement.StaffMemberId, Message = NotOn(method, S) }));
    }

    /// <summary>
    /// Says which feature makes a payment.
    /// </summary>
    /// <param name="method">How it is paid.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>The message.</returns>
    public static string NotOn(NetPayMethod method, IStringLocalizer S)
        => method == NetPayMethod.Check ? S["Turn on the 'Checks' feature to pay by check."] : S["Turn on the 'Direct Deposit' feature to pay to a bank account."];
}
