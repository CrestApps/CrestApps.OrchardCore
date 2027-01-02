using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Says who gets which report by e-mail, before a person approves a subscription or a send.
/// </summary>
internal sealed class ReportSubscriptionCallDescriber : IAIToolCallDescriber
{
    private readonly IReportSubscriptionStore _subscriptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportSubscriptionCallDescriber"/> class.
    /// </summary>
    /// <param name="subscriptions">The report subscriptions.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ReportSubscriptionCallDescriber(
        IReportSubscriptionStore subscriptions,
        IStringLocalizer<ReportSubscriptionCallDescriber> stringLocalizer)
    {
        _subscriptions = subscriptions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // The access rule let the caller manage this subscription.
        var id = ReportsAIToolBase.ReadString(arguments, "id");
        var existing = id is null ? null : await _subscriptions.FindByIdAsync(id, cancellationToken);

        if ((id is not null || toolName == SendReportSubscriptionTool.TheName) && existing is null)
        {
            return S["This will be refused: no report subscription has the id '{0}'.", id];
        }

        if (toolName == SendReportSubscriptionTool.TheName)
        {
            return S["E-mail the report subscription '{0}' now to {1}. It can't be taken back.", existing.Name, existing.Recipients];
        }

        if (SaveReportSubscriptionTool.ReadInput(arguments, existing, out var input) is not null)
        {
            return null;
        }

        if (!input.IsEnabled)
        {
            return S["Save the report subscription '{0}' turned off, so it e-mails nobody.", input.Name];
        }

        return input.Frequency switch
        {
            ReportSubscriptionFrequency.Daily => S["E-mail the report subscription '{0}' every day to {1}, until it is turned off.", input.Name, input.Recipients],
            ReportSubscriptionFrequency.Monthly => S["E-mail the report subscription '{0}' every month to {1}, until it is turned off.", input.Name, input.Recipients],
            _ => S["E-mail the report subscription '{0}' every week to {1}, until it is turned off.", input.Name, input.Recipients],
        };
    }
}
