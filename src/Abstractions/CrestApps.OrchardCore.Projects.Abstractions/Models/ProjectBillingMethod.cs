namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// How a project is billed.
/// </summary>
public enum ProjectBillingMethod
{
    /// <summary>The approved time and materials are billed.</summary>
    TimeAndMaterials,

    /// <summary>A fixed price, billed by milestones through the project's agreement.</summary>
    FixedPrice,

    /// <summary>Drawn from a retainer agreement.</summary>
    Retainer,

    /// <summary>Not billed.</summary>
    NonBillable,
}
