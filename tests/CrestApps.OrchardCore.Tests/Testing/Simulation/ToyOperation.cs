namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// An operation of the toy systems.
/// </summary>
/// <param name="Kind">What is done.</param>
/// <param name="Key">To which of a few things.</param>
/// <param name="Value">With what.</param>
public sealed record ToyOperation(string Kind, int Key, int Value);
