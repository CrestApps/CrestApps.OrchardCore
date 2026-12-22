namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// A tenant an <see cref="OrchardTestHost"/> set up for a test.
/// </summary>
/// <param name="Name">The tenant name.</param>
/// <param name="BaseAddress">The tenant's address, ending with a slash.</param>
public sealed record TestTenant(string Name, Uri BaseAddress);
