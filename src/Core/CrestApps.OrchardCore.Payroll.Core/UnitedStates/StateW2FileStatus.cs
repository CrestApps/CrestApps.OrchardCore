using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Whether a state takes Forms W-2, and whether this site has its file.
/// </summary>
public enum StateW2FileStatus
{
    /// <summary>The state's file can be written.</summary>
    Supported,

    /// <summary>The state takes Forms W-2, but its file can't be written, for the reason given.</summary>
    Refused,

    /// <summary>The state doesn't take Forms W-2.</summary>
    NotFiled,
}
