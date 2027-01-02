using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;

/// <summary>The insights dashboard widget.</summary>
public class ProfessionalServicesInsightsWidgetViewModel
{
    public IReadOnlyList<ProfessionalServicesInsight> Insights { get; set; } = [];

    public int Open { get; set; }

    public bool CanView { get; set; }
}
