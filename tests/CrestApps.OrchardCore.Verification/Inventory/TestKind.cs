namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The kinds of test suite, from the closest to what a person sees to the furthest.
/// </summary>
internal enum TestKind
{
    /// <summary>
    /// Drives a site in a browser.
    /// </summary>
    Browser,

    /// <summary>
    /// Runs against a site without a browser.
    /// </summary>
    Integration,

    /// <summary>
    /// Turns features on, each on a tenant of its own.
    /// </summary>
    Activation,

    /// <summary>
    /// Runs several nodes on shared services.
    /// </summary>
    Distributed,

    /// <summary>
    /// Needs no site.
    /// </summary>
    Unit,
}
