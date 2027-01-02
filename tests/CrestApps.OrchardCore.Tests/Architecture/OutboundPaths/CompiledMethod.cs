namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// What a compiled method body calls and which texts it loads.
/// </summary>
/// <param name="AssemblyName">The assembly the method is in.</param>
/// <param name="TypeName">The full name of the type that declares the method in the source.</param>
/// <param name="MethodName">The method as it is written in the source.</param>
/// <param name="Calls">The members the body calls.</param>
/// <param name="Texts">The string literals the body loads, constants of other types included.</param>
/// <param name="ParameterTypes">The full names of the types the method takes.</param>
public sealed record CompiledMethod(
    string AssemblyName,
    string TypeName,
    string MethodName,
    IReadOnlyList<CompiledCallSite> Calls,
    IReadOnlyList<string> Texts,
    IReadOnlyList<string> ParameterTypes);
