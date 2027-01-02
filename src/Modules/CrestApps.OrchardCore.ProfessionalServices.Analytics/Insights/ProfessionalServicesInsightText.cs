using System.Globalization;
using CrestApps.OrchardCore.Payments;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Writes an insight card in the reader's language: its title and a sentence per reason, from the codes and figures the
/// detection kept. Days are pure dates (an agreement's last day), shown as they are.
/// </summary>
public sealed class ProfessionalServicesInsightText
{
    private readonly IMoneyFormatter _money;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesInsightText"/> class.
    /// </summary>
    public ProfessionalServicesInsightText(IStringLocalizer<ProfessionalServicesInsightText> stringLocalizer, IMoneyFormatter money)
    {
        S = stringLocalizer;
        _money = money;
    }

    /// <summary>
    /// The title of a card, such as "Ticket volume spike: Contoso".
    /// </summary>
    public string Title(ProfessionalServicesInsight insight)
    {
        ArgumentNullException.ThrowIfNull(insight);

        var name = string.IsNullOrWhiteSpace(insight.SubjectName) ? insight.SubjectId : insight.SubjectName;

        return (insight.Kind, insight.SubjectKind) switch
        {
            (ProfessionalServicesInsightKind.TicketVolume, ProfessionalServicesInsightSubjects.Site) => S["Ticket volume spike on the site"],
            (ProfessionalServicesInsightKind.TicketVolume, ProfessionalServicesInsightSubjects.Desk) => S["Ticket volume spike on the desk {0}", name],
            (ProfessionalServicesInsightKind.TicketVolume, _) => S["Ticket volume spike for {0}", name],
            _ => S["Agreement at risk: {0}", name],
        };
    }

    /// <summary>
    /// The name of a kind.
    /// </summary>
    public string Kind(ProfessionalServicesInsightKind kind)
        => kind == ProfessionalServicesInsightKind.TicketVolume ? S["Ticket volume"] : S["At-risk agreement"];

    /// <summary>
    /// The name of a severity.
    /// </summary>
    public string Severity(ProfessionalServicesInsightSeverity severity)
        => severity == ProfessionalServicesInsightSeverity.High ? S["High"] : S["Medium"];

    /// <summary>
    /// The name of a state.
    /// </summary>
    public string Status(ProfessionalServicesInsightStatus status)
        => status switch
        {
            ProfessionalServicesInsightStatus.Open => S["Open"],
            ProfessionalServicesInsightStatus.Dismissed => S["Dismissed"],
            ProfessionalServicesInsightStatus.Handled => S["Handled"],
            _ => S["Cleared"],
        };

    /// <summary>
    /// The sentence of a reason.
    /// </summary>
    public string Reason(ProfessionalServicesInsightReason reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        var count = reason.Count ?? 0;
        var days = reason.Days ?? 0;

        return reason.Code switch
        {
            ProfessionalServicesInsightReasons.TicketSpike or ProfessionalServicesInsightReasons.RisingTickets when reason.Percent is { } percent
                => S["{0} tickets in the last {1} days, {2}% more than the usual {3}.", count, days, Number(percent), Number(reason.Baseline ?? 0)],
            ProfessionalServicesInsightReasons.TicketSpike or ProfessionalServicesInsightReasons.RisingTickets
                => S["{0} tickets in the last {1} days, where there were usually none.", count, days],
            ProfessionalServicesInsightReasons.EntitlementBurn when reason.Date is { } runsOut
                => S["{0}% of '{1}' is used with {2}% of its period gone; at this rate it runs out on {3}.", Number(reason.Percent ?? 0), reason.Name, Number(reason.Baseline ?? 0), Day(runsOut)],
            ProfessionalServicesInsightReasons.EntitlementBurn
                => S["{0}% of '{1}' is used with {2}% of its period gone.", Number(reason.Percent ?? 0), reason.Name, Number(reason.Baseline ?? 0)],
            ProfessionalServicesInsightReasons.EndingWithoutRenewal
                => S["It ends on {0}, in {1} days, and has no renewal.", Day(reason.Date), days],
            ProfessionalServicesInsightReasons.NegativeMargin
                => S["It lost {0} over the last {1} days.", Money(-(reason.Amount ?? 0), reason.Currency), days],
            ProfessionalServicesInsightReasons.LowMargin
                => S["Its margin over the last {0} days is {1}%, under the {2}% minimum.", days, Number(reason.Percent ?? 0), Number(reason.Baseline ?? 0)],
            ProfessionalServicesInsightReasons.SlaBreaches
                => S["{0} of the account's {1} tickets of the last {2} days missed a service level target.", count, Number(reason.Baseline ?? 0), days],
            _ => reason.Code,
        };
    }

    private string Money(decimal amount, string currency)
        => string.IsNullOrEmpty(currency) ? Number(amount) : _money.Format(amount, currency);

    private static string Number(decimal value)
        => value.ToString("#,0.##", CultureInfo.CurrentCulture);

    private static string Day(DateOnly? day)
        => day?.ToString("d", CultureInfo.CurrentCulture);
}
