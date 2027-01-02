using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Asterisk.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;
using CompiledMethod = CrestApps.OrchardCore.Tests.Architecture.OutboundPaths.CompiledMethod;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A permit proves that the outbound rules were asked. These tests keep it that way: only the gate makes one, and a
/// method that reaches a person takes one or leads through the guard that uses one.
/// </summary>
public sealed class OutboundPermitArchitectureTests
{
    private const string Gate = "CrestApps.OrchardCore.OutboundRules.Core.Services.DefaultOutboundRulesGate";

    // Orchard Core's contracts have no room for a permit. Every provider they lead to is a GuardedSmsProvider, which asks
    // the gate itself, and the raw provider is only reached through that guard.
    private static readonly HashSet<string> _throughTheGuard = new(StringComparer.Ordinal)
    {
        "CrestApps.OrchardCore.Dispatch.Integrations.SmsVisitNoticeSender.SendAsync",
        "CrestApps.OrchardCore.AI.Agent.Communications.SendSmsTool.InvokeCoreAsync",
        "CrestApps.OrchardCore.AI.Agent.Communications.SendTestSmsTool.InvokeCoreAsync",
        "CrestApps.OrchardCore.Telnyx.Services.TelnyxSmsProvider.SendMessageAsync",
    };

    private static readonly Lazy<IReadOnlyList<CompiledMethod>> _methods = new(() =>
        [.. OutboundPathInventory.ProductAssemblies().Values.SelectMany(CompiledMethodReader.Read)]);

    [Fact]
    public void OnlyTheGate_MakesAPermit()
    {
        // Act
        var makers = _methods.Value
            .Where(method => method.Calls.Any(call => call.CalledType == typeof(OutboundPermit).FullName && call.CalledMethod == ".ctor"))
            .Select(method => method.TypeName)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var friends = typeof(OutboundPermit).Assembly
            .GetCustomAttributes(typeof(InternalsVisibleToAttribute), inherit: false)
            .Cast<InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName.Split(',')[0])
            .ToList();

        // Assert
        Assert.Equal([Gate], makers);
        Assert.Empty(typeof(OutboundPermit).GetConstructors());

        // Nobody else can, the tests included: they get their permits from the real gate.
        Assert.Equal(["CrestApps.OrchardCore.OutboundRules.Core"], friends);
    }

    [Fact]
    public void EveryMethodThatReachesAPerson_TakesAPermitOrGoesThroughTheGuard()
    {
        // Arrange
        var sites = OutboundPathList.Read().Sites
            .Where(site => site.Value.Count > 0)
            .Select(site => $"{site.Key.TypeName}.{site.Key.MethodName}")
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var without = _methods.Value
            .GroupBy(method => $"{method.TypeName}.{method.MethodName}", StringComparer.Ordinal)
            .Where(method => sites.Contains(method.Key) && !_throughTheGuard.Contains(method.Key) && !HandlesAPermit(method))
            .Select(method => method.Key)
            .ToList();

        // Assert
        Assert.True(without.Count == 0, $"These methods reach a person without a permit. Take the OutboundLeg or OutboundPermit that IOutboundRulesGate gave, and hand it to the adapter:{Environment.NewLine}{string.Join(Environment.NewLine, without)}");
    }

    [Fact]
    public void TheListOfWhatGoesThroughTheGuard_HasNothingStale()
    {
        // Arrange
        var sites = OutboundPathList.Read().Sites.Keys
            .Select(site => $"{site.TypeName}.{site.MethodName}")
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.Empty(_throughTheGuard.Except(sites));
    }

    [Theory]
    [InlineData(typeof(TelnyxOriginateRequest))]
    [InlineData(typeof(AsteriskAriOriginateRequest))]
    public void ARequestForACall_CarriesItsLeg(Type request)
    {
        // Assert
        Assert.Contains(request.GetProperties(), property => property.PropertyType == typeof(OutboundLeg));
    }

    [Theory]
    [InlineData(typeof(ISmsDispatcher), nameof(ISmsDispatcher.SendAsync))]
    [InlineData(typeof(ISmsDispatchProvider), nameof(ISmsDispatchProvider.DispatchAsync))]
    [InlineData(typeof(ISmsMediaDispatchProvider), nameof(ISmsMediaDispatchProvider.DispatchAsync))]
    [InlineData(typeof(ISmsMediaSender), nameof(ISmsMediaSender.SendAsync))]
    [InlineData(typeof(ISmsProviderRouter), nameof(ISmsProviderRouter.SendAsync))]
    public void AContractThatSendsAText_TakesThePermit(Type contract, string method)
    {
        // Act
        var declared = contract.GetMethods().Where(item => item.Name == method).ToList();

        // Assert
        Assert.NotEmpty(declared);
        Assert.All(declared, item => Assert.Contains(item.GetParameters(), parameter => parameter.ParameterType == typeof(OutboundPermit)));
    }

    [Fact]
    public void AnAdapterWithoutAPermit_IsCaught()
    {
        // Arrange
        var sample = CompiledMethodReader.Read(typeof(OutboundPermitArchitectureTests).Assembly.Location)
            .Where(method => method.TypeName == typeof(OutboundPathSample).FullName)
            .ToLookup(method => method.MethodName, StringComparer.Ordinal);

        // Assert
        Assert.False(HandlesAPermit(sample[nameof(OutboundPathSample.SendFromALambdaAsync)]));
        Assert.True(HandlesAPermit(sample[nameof(OutboundPathSample.SendWithAPermitAsync)]));
    }

    // The parts of a method the compiler split it into count together.
    private static bool HandlesAPermit(IEnumerable<CompiledMethod> parts)
        => parts.Any(part =>
            part.ParameterTypes.Any(IsPermit) ||
            part.Calls.Any(call => IsPermit(call.CalledType) || call.CalledMethod is "set_Leg" or "get_Permit"));

    private static bool IsPermit(string typeName)
        => typeName == typeof(OutboundPermit).FullName || typeName == typeof(OutboundLeg).FullName;
}
