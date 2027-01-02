using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Records who suspended a child tenant and why, so an automation, such as the workflow of a payment, lifts only the
/// suspensions automations made.
/// </summary>
public sealed class ChildTenantSuspension
{
    /// <summary>
    /// The most characters a reason keeps.
    /// </summary>
    public const int MaxReasonLength = 500;

    /// <summary>
    /// Gets or sets a value indicating whether an automation, such as a workflow, suspended the child tenant, as opposed
    /// to a person.
    /// </summary>
    public bool IsByAutomation { get; set; }

    /// <summary>
    /// Gets or sets the name of the person or the automation that suspended the child tenant.
    /// </summary>
    public string ByName { get; set; }

    /// <summary>
    /// Gets or sets why the child tenant was suspended, or <see langword="null"/>.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets when the child tenant was suspended.
    /// </summary>
    public DateTime SuspendedUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is down for maintenance, which its visitors are told.
    /// </summary>
    public bool IsMaintenance { get; set; }

    /// <summary>
    /// Gets or sets the version of the tenant's settings the suspension was made with. The suspension counts only while the
    /// tenant has that version. <see cref="ChildTenantInfo.Suspension"/> compares them.
    /// </summary>
    public string SettingsVersionId { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who keeps a child tenant suspended that an automation suspended.
    /// </summary>
    public string HeldByName { get; set; }

    /// <summary>
    /// Gets or sets why the child tenant is kept suspended, or <see langword="null"/>.
    /// </summary>
    public string HoldReason { get; set; }

    /// <summary>
    /// Gets or sets when a person decided to keep the child tenant suspended, or <see langword="null"/>.
    /// </summary>
    public DateTime? HeldUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether an automation may resume the child tenant: an automation suspended it, and nobody
    /// decided to keep it suspended.
    /// </summary>
    [JsonIgnore]
    public bool CanBeLiftedByAutomation => IsByAutomation && HeldUtc is null;

    /// <summary>
    /// Returns a reason the way it is stored: trimmed and cut to <see cref="MaxReasonLength"/> characters.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The reason, or <see langword="null"/> when it is empty.</returns>
    public static string NormalizeReason(string reason)
    {
        reason = reason?.Trim();

        if (string.IsNullOrEmpty(reason))
        {
            return null;
        }

        return reason.Length > MaxReasonLength
            ? reason.Substring(0, MaxReasonLength)
            : reason;
    }
}
