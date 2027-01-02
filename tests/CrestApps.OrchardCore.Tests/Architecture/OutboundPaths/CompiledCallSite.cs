namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// One call found in a compiled method body.
/// </summary>
/// <param name="AssemblyName">The assembly the calling method is in.</param>
/// <param name="TypeName">The full name of the type that declares the calling method.</param>
/// <param name="MethodName">The method as it is written in the source: a call inside an async method, a lambda or a local function is counted for the method that declares it.</param>
/// <param name="CalledType">The full name of the type whose member is called.</param>
/// <param name="CalledMethod">The name of the called member.</param>
public sealed record CompiledCallSite(
    string AssemblyName,
    string TypeName,
    string MethodName,
    string CalledType,
    string CalledMethod);
