namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// The person who becomes the first local administrator of a child tenant.
/// </summary>
/// <param name="Email">Their e-mail address, which the invitation goes to.</param>
/// <param name="Name">Their name, or <see langword="null"/>.</param>
public sealed record ChildAdministratorRequest(string Email, string Name = null);
