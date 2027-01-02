namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;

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
