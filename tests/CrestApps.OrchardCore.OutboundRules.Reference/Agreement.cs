namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// Something a person agreed to, or did that counts as agreeing.
/// </summary>
/// <param name="Strength">How they agreed.</param>
/// <param name="Deal">For an implied agreement, what it comes from: <c>purchase</c> or <c>inquiry</c>.</param>
/// <param name="ForTexts">Whether it is about texts. Calls otherwise.</param>
/// <param name="For">What for.</param>
/// <param name="NamesMadeVoice">Whether its words name a voice that isn't a live person's.</param>
/// <param name="NamesAutodialer">Whether its words name a system that calls from a list.</param>
/// <param name="GivenUtc">When.</param>
/// <param name="TakenBackUtc">When they took it back.</param>
public sealed record Agreement(
    AgreementStrength Strength,
    string Deal,
    bool ForTexts,
    ContactReason For,
    bool NamesMadeVoice,
    bool NamesAutodialer,
    DateTime GivenUtc,
    DateTime? TakenBackUtc);
