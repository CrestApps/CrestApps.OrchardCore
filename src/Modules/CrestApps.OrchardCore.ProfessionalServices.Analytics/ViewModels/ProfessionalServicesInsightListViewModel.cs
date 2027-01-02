using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;

/// <summary>The insights list.</summary>
public class ProfessionalServicesInsightListViewModel
{
    public ProfessionalServicesInsightListOptions Options { get; set; } = new();

    public AdminListContext<ProfessionalServicesInsight> List { get; set; }

    /// <summary>Gets or sets whether the person may change the cards they see with every reason.</summary>
    public bool CanManage { get; set; }
}
