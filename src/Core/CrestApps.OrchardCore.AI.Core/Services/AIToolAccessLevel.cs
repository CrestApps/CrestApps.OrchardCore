using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// How open an access rule is, to compare a posted rule with the stored one: who may call the record, what it does and
/// whether each call needs an approval.
/// </summary>
/// <param name="Callers">Who may call the record.</param>
/// <param name="Kind">What the record does, or <see cref="AIToolKind.Unspecified"/> for a record without a kind.</param>
/// <param name="RequiresApproval">Whether each call needs an approval.</param>
public readonly record struct AIToolAccessLevel(AIToolCallers Callers, AIToolKind Kind, bool RequiresApproval);

/// <summary>
/// How a posted access rule loosens the stored one.
/// </summary>
[Flags]
public enum AIToolAccessLoosening
{
    /// <summary>
    /// It loosens nothing.
    /// </summary>
    None = 0,

    /// <summary>
    /// More callers may call the record.
    /// </summary>
    Callers = 1,

    /// <summary>
    /// The record says it does less.
    /// </summary>
    Kind = 2,

    /// <summary>
    /// Calls no longer need an approval.
    /// </summary>
    Approval = 4,
}
