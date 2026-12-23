using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Describes an originator to the transport that moves its files.
/// </summary>
internal static class AchTransportOriginators
{
    /// <summary>
    /// Describes an originator.
    /// </summary>
    /// <param name="profile">The originator.</param>
    /// <param name="account">The bank account it sends from, whose bank receives the files when the originator names no
    /// other.</param>
    /// <returns>The originator, or <see langword="null"/> when the profile no longer exists.</returns>
    public static AchTransportOriginator Of(AchOriginatorProfile profile, BankAccount account)
        => profile is null
            ? null
            : new AchTransportOriginator
            {
                Id = profile.ItemId,
                Name = profile.Name,
                ImmediateDestination = string.IsNullOrWhiteSpace(profile.ImmediateDestination) ? account?.RoutingNumber : profile.ImmediateDestination,
                ImmediateOrigin = profile.ImmediateOrigin,
            };
}
