namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// The settings of the Rates tasks; each task uses the ones it has.
/// </summary>
public class RatesTaskViewModel
{
    /// <summary>Gets or sets the work role, by id or code.</summary>
    public string WorkRole { get; set; }

    /// <summary>Gets or sets whether the role is to be on: true or false.</summary>
    public string Active { get; set; }

    public string RateCard { get; set; }

    public string Status { get; set; }
}
