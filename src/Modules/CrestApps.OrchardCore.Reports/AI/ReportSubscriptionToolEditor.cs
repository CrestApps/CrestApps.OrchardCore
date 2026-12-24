using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Checks what the report subscription tools enter for a subscription and copies it onto the subscription, with the
/// checks of the subscription editor that are not permissions: a built-in report that exists, up to 50 email addresses,
/// an hour and a day in range, and a file format that exists. The tools check no permission.
/// </summary>
internal static class ReportSubscriptionToolEditor
{
    private static readonly EmailAddressAttribute _emailAddress = new();

    /// <summary>
    /// Checks what was entered and, when it is all right, copies it onto <paramref name="subscription"/>.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="input">What was entered.</param>
    /// <param name="subscription">The subscription to change.</param>
    /// <returns>The problems; empty when the subscription was changed.</returns>
    public static IReadOnlyList<string> Apply(IServiceProvider services, ReportSubscriptionInput input, ReportSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(subscription);

        var errors = new List<string>();
        var descriptor = string.IsNullOrEmpty(input.ReportName)
            ? null
            : services.GetRequiredService<IReportManager>().GetDescriptor(input.ReportName);

        if (descriptor is null)
        {
            errors.Add("Choose a report.");
        }

        var recipients = ReportSubscriptionEditor.SplitRecipients(input.Recipients);

        if (recipients.Count == 0 || recipients.Count > ReportSubscriptionEditor.MaxRecipients || recipients.Any(address => !_emailAddress.IsValid(address)))
        {
            errors.Add("Enter up to 50 email addresses, separated by commas.");
        }

        if (input.Hour is < 0 or > 23 || input.DayOfMonth is < 1 or > 28)
        {
            errors.Add("Choose an hour from 0 to 23, and a day of the month from 1 to 28.");
        }

        if (!string.IsNullOrWhiteSpace(input.AttachmentFormat) && services.GetRequiredService<IReportExportManager>().GetDescriptor(input.AttachmentFormat) is null)
        {
            errors.Add("Choose a file format, or none.");
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        subscription.Name = string.IsNullOrWhiteSpace(input.Name)
            ? services.GetRequiredService<IStringLocalizerFactory>().Localize(descriptor.DisplayName).Value
            : input.Name.Trim();
        subscription.ReportName = descriptor.Name;
        subscription.Frequency = input.Frequency;
        subscription.DayOfWeek = input.DayOfWeek;
        subscription.DayOfMonth = input.DayOfMonth;
        subscription.Hour = input.Hour;
        subscription.Recipients = string.Join(", ", recipients);
        subscription.AttachmentFormat = string.IsNullOrWhiteSpace(input.AttachmentFormat) ? null : input.AttachmentFormat;
        subscription.IsEnabled = input.IsEnabled;

        return errors;
    }
}
