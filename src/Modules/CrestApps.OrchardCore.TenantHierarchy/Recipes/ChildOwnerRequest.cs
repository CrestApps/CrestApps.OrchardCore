namespace CrestApps.OrchardCore.TenantHierarchy.Recipes;

/// <summary>
/// The owner of a child tenant as the <c>TenantHierarchyChildOwners</c> recipe step reads it.
/// </summary>
/// <param name="ChildEntryId">The registry entry id of the child tenant, or <see langword="null"/>.</param>
/// <param name="ChildSlug">The slug of the child tenant, or <see langword="null"/>.</param>
/// <param name="Owner">The record, written as <c>Kind:Id</c>, or <see langword="null"/> for no owner.</param>
internal sealed record ChildOwnerRequest(string ChildEntryId, string ChildSlug, string Owner);
