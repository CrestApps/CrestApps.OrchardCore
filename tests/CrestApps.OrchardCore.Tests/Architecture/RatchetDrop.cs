namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// An offender that is gone, or offends less than its allowlist records.
/// </summary>
/// <param name="Allowlist">The allowlist, as class and field, such as <c>MethodLengthRatchetTests._known</c>.</param>
/// <param name="Group">The inner dictionary the entry is in, when the allowlist has one for each pattern.</param>
/// <param name="Key">The offender.</param>
/// <param name="Recorded">The measure the allowlist records.</param>
/// <param name="Measure">Today's measure; zero when it no longer offends.</param>
internal sealed record RatchetDrop(string Allowlist, string Group, string Key, int Recorded, int Measure);
