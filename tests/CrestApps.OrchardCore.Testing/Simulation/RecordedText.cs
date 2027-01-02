namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A text message a test site would have sent.
/// </summary>
/// <param name="To">The recipient's phone number.</param>
/// <param name="From">The sending phone number, or <see langword="null"/> for the provider's default.</param>
/// <param name="Body">The text.</param>
/// <param name="ProviderName">The provider the site asked for, or <see langword="null"/> for its default.</param>
public sealed record RecordedText(string To, string From, string Body, string ProviderName);
