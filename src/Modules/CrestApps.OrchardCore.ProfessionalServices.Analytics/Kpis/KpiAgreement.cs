namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// An agreement with its recurring amount. <paramref name="CancelledOn"/> is the first day it no longer bills: the day
/// it was cancelled, or the day after it expired or was renewed.
/// <paramref name="IsRenewal"/> marks a renewal of an earlier agreement and <paramref name="EndedByRenewal"/> one a
/// renewal replaced, so a renewal is neither new nor churned revenue. <paramref name="End"/> is its last day,
/// <paramref name="Status"/> where it stands (such as <c>Active</c>) and <paramref name="RenewalOf"/> the agreement it
/// renews.
/// </summary>
public sealed record KpiAgreement(
    string Id,
    string Account,
    string Kind,
    DateOnly Start,
    DateOnly? CancelledOn,
    decimal? RecurringAmount,
    KpiFrequency RecurringFrequency,
    bool IsRenewal = false,
    bool EndedByRenewal = false,
    string Number = null,
    string Name = null,
    DateOnly? End = null,
    string Status = null,
    string RenewalOf = null);
