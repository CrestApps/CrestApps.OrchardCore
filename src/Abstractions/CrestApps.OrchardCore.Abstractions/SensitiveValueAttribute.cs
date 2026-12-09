namespace CrestApps.OrchardCore;

/// <summary>
/// Marks an editor value that holds sensitive details no field name gives away, such as a store's bank account in its
/// bank-transfer instructions. The AI tools treat it as a secret: they never send it to the model and never take it from
/// the model, and they say only whether it is set, so a person enters it on the admin page. On a value that is not text,
/// such as a switch that renews a webhook key, the tools neither show nor change it.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class SensitiveValueAttribute : Attribute
{
}
