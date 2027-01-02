using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.AI.Calls;

/// <summary>
/// Says to whom an estimate would be sent and for how much, read from the estimate.
/// </summary>
internal sealed class EstimateCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EstimateCallDescriber(IStringLocalizer<EstimateCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var key = AIModuleTools.ReadString(arguments, "estimate");
        var estimate = await EstimateToolSupport.FindAsync(arguments.Services, key, cancellationToken);

        if (estimate is null)
        {
            return S["This will be refused: no estimate has the number or id '{0}'.", key];
        }

        if (estimate.Status is not (EstimateStatus.Draft or EstimateStatus.Sent))
        {
            return S["This will be refused: estimate {0} is no longer waiting for an answer.", estimate.Number ?? key];
        }

        var customer = InvoiceCallText.Customer(estimate.BillTo);
        var total = AIToolCallText.Money(estimate.Totals?.Total ?? 0m, estimate.Currency);

        // Without e-mail the tool only numbers the estimate, so that its link can be shared.
        if (!arguments.Services.GetRequiredService<EstimateSender>().CanSend)
        {
            return S["Mark the estimate for {0} of {1} as sent. The site's e-mail is off, so nothing is e-mailed.", customer, total];
        }

        return (estimate.RecipientEmail ?? estimate.BillTo?.Contact?.Email) is { Length: > 0 } email
            ? S["E-mail the estimate for {0} of {1} to {2}. They can accept it from then on.", customer, total, email]
            : S["Mark the estimate for {0} of {1} as sent. It can't be e-mailed, because the customer has no e-mail address.", customer, total];
    }
}
