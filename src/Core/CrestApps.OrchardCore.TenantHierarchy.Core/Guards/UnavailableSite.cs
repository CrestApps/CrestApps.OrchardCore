namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// What a page of the host says about an address of a hierarchy whose tenant doesn't answer.
/// </summary>
/// <param name="State">Why it doesn't answer.</param>
/// <param name="OwnerUrl">The page of the running parent tenant where the people who run the site see what to do; <see langword="null"/> when there is none.</param>
public sealed record UnavailableSite(UnavailableSiteState State, string OwnerUrl = null);
