namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// An activity stranded in an intermediate status that recovery would act on.
/// </summary>
/// <param name="ActivityItemId">The activity's identifier.</param>
/// <param name="CampaignId">The campaign it belongs to, or <see langword="null"/>.</param>
/// <param name="Status">The status it is stranded in.</param>
/// <param name="ReservedUtc">When it was last reserved, or <see langword="null"/>.</param>
/// <param name="WouldRequeue"><see langword="true"/> when it was provably never answered and recovery would put it back in the
/// queue; <see langword="false"/> when it may have reached the customer and recovery would fail it rather than dial it again.</param>
public sealed record OrphanedActivity(string ActivityItemId, string CampaignId, string Status, DateTime? ReservedUtc, bool WouldRequeue);
