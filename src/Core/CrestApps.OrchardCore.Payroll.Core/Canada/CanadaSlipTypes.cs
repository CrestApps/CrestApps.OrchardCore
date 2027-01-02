using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The kinds of a T4 or RL-1 slip, as the data sets give them.
/// </summary>
public static class CanadaSlipTypes
{
    /// <summary>A slip the agency has none of yet.</summary>
    public const string Original = "Original";

    /// <summary>A slip that replaces one filed before.</summary>
    public const string Amended = "Amended";

    /// <summary>A slip filed before that should not have been.</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>A slip of an amended filing that is as it was filed: it isn't sent again.</summary>
    public const string Unchanged = "Unchanged";
}
