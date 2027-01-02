using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;

/// <summary>The filters of the insights list.</summary>
public class ProfessionalServicesInsightListOptions
{
    /// <summary>All the states but cleared.</summary>
    public const string AnyStatus = "Any";

    public string Status { get; set; }

    public string Kind { get; set; }

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Kinds { get; set; } = [];
}

/// <summary>The insights list.</summary>
public class ProfessionalServicesInsightListViewModel
{
    public ProfessionalServicesInsightListOptions Options { get; set; } = new();

    public AdminListContext<ProfessionalServicesInsight> List { get; set; }

    /// <summary>Gets or sets whether the person may change the cards they see with every reason.</summary>
    public bool CanManage { get; set; }
}

/// <summary>The insights dashboard widget.</summary>
public class ProfessionalServicesInsightsWidgetViewModel
{
    public IReadOnlyList<ProfessionalServicesInsight> Insights { get; set; } = [];

    public int Open { get; set; }

    public bool CanView { get; set; }
}

/// <summary>The editor of the insights dashboard widget.</summary>
public class ProfessionalServicesInsightsWidgetEditViewModel
{
    public int MaxCards { get; set; }
}

/// <summary>The insight thresholds of Settings &gt; Professional services analytics.</summary>
public class ProfessionalServicesInsightSettingsViewModel
{
    public bool Enabled { get; set; }

    public int VolumeWindowDays { get; set; }

    public int VolumeBaselineWindows { get; set; }

    public int VolumeMinimumTickets { get; set; }

    public decimal VolumeStandardDeviations { get; set; }

    public decimal VolumeMinimumIncreasePercent { get; set; }

    public int EndingWithinDays { get; set; }

    public decimal BurnMinimumUsedPercent { get; set; }

    public decimal BurnLeadPoints { get; set; }

    public int MarginDays { get; set; }

    public decimal MinimumMarginPercent { get; set; }

    public int SlaBreachDays { get; set; }

    public int SlaBreachMinimum { get; set; }
}
