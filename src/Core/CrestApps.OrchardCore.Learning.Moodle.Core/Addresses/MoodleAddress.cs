namespace CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;

/// <summary>
/// What an address of a Moodle site leads to.
/// </summary>
/// <param name="Kind">What the page was about.</param>
/// <param name="Id">The number Moodle gave it, or the code of a certificate or a badge, when the address has one.</param>
/// <param name="Alias">Another name of it, as <see cref="MoodleAddressNames"/> writes them, when the address has no number of its own.</param>
public sealed record MoodleAddress(MoodleAddressKind Kind, string Id = null, string Alias = null);
