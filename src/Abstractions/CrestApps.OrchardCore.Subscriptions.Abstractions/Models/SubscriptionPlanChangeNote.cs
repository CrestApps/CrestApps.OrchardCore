namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// One thing that is different with the new plan, in the language of the person who reads it.
/// </summary>
/// <param name="Kind">What it tells.</param>
/// <param name="Text">The text.</param>
public sealed record SubscriptionPlanChangeNote(SubscriptionPlanChangeNoteKind Kind, string Text);
