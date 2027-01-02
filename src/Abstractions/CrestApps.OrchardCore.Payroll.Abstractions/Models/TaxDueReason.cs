using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// Why a deposit is due on its day.
/// </summary>
public enum TaxDueReason
{
    /// <summary>
    /// The deposit schedule says so.
    /// </summary>
    Schedule,

    /// <summary>
    /// The taxes of the period came to the agency's next-day amount.
    /// </summary>
    NextDay,

    /// <summary>
    /// The taxes are small enough to be paid with the return.
    /// </summary>
    WithReturn,

    /// <summary>
    /// The taxes are small enough to be carried to a later quarter.
    /// </summary>
    Carried,

    /// <summary>
    /// No date is known: the payee bills them, or says when.
    /// </summary>
    NoDueDate,
}
