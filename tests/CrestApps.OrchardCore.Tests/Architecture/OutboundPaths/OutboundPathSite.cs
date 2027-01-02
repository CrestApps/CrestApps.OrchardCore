namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// One method that reaches a carrier, and how.
/// </summary>
/// <param name="AssemblyName">The assembly.</param>
/// <param name="TypeName">The full name of the type.</param>
/// <param name="MethodName">The method as it is written in the source.</param>
/// <param name="Primitive">What it uses: one of the names of <see cref="OutboundPathInventory"/>.</param>
public sealed record OutboundPathSite(
    string AssemblyName,
    string TypeName,
    string MethodName,
    string Primitive)
{
    /// <inheritdoc/>
    public override string ToString()
        => $"{AssemblyName} | {TypeName} | {MethodName} | {Primitive}";
}
