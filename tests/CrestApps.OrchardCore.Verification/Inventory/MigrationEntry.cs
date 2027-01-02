namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// A data migration class. Orchard Core keeps the version of a site under the full name of the class.
/// </summary>
/// <param name="ClassName">The full name of the class.</param>
/// <param name="LastVersion">The version a site has after the last step.</param>
/// <param name="UpdateSteps">The versions an <c>UpdateFrom</c> step starts from, in order.</param>
internal sealed record MigrationEntry(string ClassName, int LastVersion, IReadOnlyList<int> UpdateSteps);
