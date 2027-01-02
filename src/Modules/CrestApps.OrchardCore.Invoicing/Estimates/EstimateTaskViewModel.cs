namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// The editor of an estimate workflow task. Each task shows the fields it has; all of them are Liquid expressions.
/// </summary>
public class EstimateTaskViewModel
{
    public string EstimateId { get; set; }

    public string SectionId { get; set; }

    public string Target { get; set; }

    public string OutputName { get; set; }
}
