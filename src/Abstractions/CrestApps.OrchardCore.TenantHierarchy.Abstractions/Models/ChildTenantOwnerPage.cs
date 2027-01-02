namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Where the person who runs a child tenant that is offline puts it right.
/// </summary>
/// <param name="Url">The address of the page, in the parent tenant.</param>
/// <param name="BringsItBack">Whether what the person does there brings the child tenant back, such as paying for it. When it doesn't, they are told to contact the parent.</param>
public sealed record ChildTenantOwnerPage(string Url, bool BringsItBack);
