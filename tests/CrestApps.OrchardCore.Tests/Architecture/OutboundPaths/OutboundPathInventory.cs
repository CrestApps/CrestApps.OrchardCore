using System.IO;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// Finds every place in the compiled product that reaches a carrier: it places or transfers a call, sends a text, or
/// takes the HTTP client of a carrier. The inventory reads the compiled code, so a call through a helper or a new
/// adapter is found wherever it is written.
/// </summary>
internal static class OutboundPathInventory
{
    private const string TelnyxApiClient = "CrestApps.OrchardCore.Telnyx.Services.TelnyxApiClient";
    private const string AsteriskAriClient = "CrestApps.OrchardCore.Asterisk.Services.IAsteriskAriClient";
    private const string AsteriskTelephonyProviderBase = "CrestApps.OrchardCore.Asterisk.Services.AsteriskTelephonyProviderBase";

    // The carrier's own client is the primitive; what calls it is the inventory.
    private static readonly HashSet<string> _carrierClients = new(StringComparer.Ordinal)
    {
        TelnyxApiClient,
        "CrestApps.OrchardCore.Asterisk.Services.AsteriskAriClient",
    };

    // The member that is called, and the name of the primitive it is.
    private static readonly Dictionary<string, string> _primitives = new(StringComparer.Ordinal)
    {
        [$"{TelnyxApiClient}.OriginateAsync"] = TelnyxOriginate,
        [$"{TelnyxApiClient}.TransferAsync"] = TelnyxTransfer,
        [$"{AsteriskAriClient}.OriginateAsync"] = AsteriskOriginate,
        ["OrchardCore.Sms.ISmsService.SendAsync"] = "sms-service",
        ["OrchardCore.Sms.ISmsProvider.SendAsync"] = "sms-provider",
        ["CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services.ISmsDispatchProvider.DispatchAsync"] = "sms-dispatch-provider",
        ["CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services.ISmsMediaDispatchProvider.DispatchAsync"] = "sms-media-dispatch-provider",
        ["CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services.ISmsMediaSender.SendAsync"] = "sms-media-sender",
    };

    // The named HTTP clients of carriers. A method that creates one talks to a carrier, whatever it does with it.
    private static readonly HashSet<string> _carrierHttpClients = new(StringComparer.Ordinal)
    {
        "Telnyx",
        "Asterisk",
        "Twilio",
        "CrestApps.Omnichannel.Messaging.Sms.Twilio",
    };

    /// <summary>
    /// A call created through Telnyx.
    /// </summary>
    public const string TelnyxOriginate = "telnyx-originate";

    /// <summary>
    /// A live call transferred through Telnyx.
    /// </summary>
    public const string TelnyxTransfer = "telnyx-transfer";

    /// <summary>
    /// A channel created through Asterisk.
    /// </summary>
    public const string AsteriskOriginate = "asterisk-originate";

    /// <summary>
    /// A live channel sent into the Asterisk dialplan.
    /// </summary>
    public const string AsteriskContinue = "asterisk-continue";

    /// <summary>
    /// A carrier's HTTP client taken by name.
    /// </summary>
    public const string CarrierHttpClient = "carrier-http-client";

    /// <summary>
    /// Finds the carrier call sites of every product assembly the tests can read.
    /// </summary>
    public static IReadOnlyList<OutboundPathSite> FindSites()
    {
        var sites = new SortedSet<OutboundPathSite>(Comparer<OutboundPathSite>.Create((left, right) => string.CompareOrdinal(left.ToString(), right.ToString())));

        foreach (var path in ProductAssemblies().Values)
        {
            foreach (var method in CompiledMethodReader.Read(path))
            {
                if (_carrierClients.Contains(method.TypeName))
                {
                    continue;
                }

                foreach (var primitive in FindPrimitives(method))
                {
                    sites.Add(new OutboundPathSite(method.AssemblyName, method.TypeName, method.MethodName, primitive));
                }
            }
        }

        return [.. sites];
    }

    /// <summary>
    /// Returns the product assemblies by name: the ones beside the tests, and the modules the test project only builds.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ProductAssemblies()
    {
        var assemblies = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll")
            .Where(path => !Path.GetFileNameWithoutExtension(path).EndsWith("Tests", StringComparison.Ordinal) &&
                !Path.GetFileNameWithoutExtension(path).Contains(".Testing", StringComparison.Ordinal))
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => path, StringComparer.Ordinal);

        foreach (var module in LayeringRatchetTests.ModuleNames())
        {
            if (!assemblies.ContainsKey(module) && LayeringRatchetTests.FindModuleAssembly(module) is { } path)
            {
                assemblies[module] = path;
            }
        }

        return assemblies;
    }

    /// <summary>
    /// Returns the names of the carrier primitives a method uses.
    /// </summary>
    /// <param name="method">The method.</param>
    internal static IEnumerable<string> FindPrimitives(CompiledMethod method)
    {
        foreach (var call in method.Calls)
        {
            if (_primitives.TryGetValue($"{call.CalledType}.{call.CalledMethod}", out var primitive))
            {
                yield return primitive;
            }

            if (string.Equals(call.CalledMethod, "CreateClient", StringComparison.Ordinal) && method.Texts.Any(_carrierHttpClients.Contains))
            {
                yield return CarrierHttpClient;
            }

            // The transfer command can also be posted by its name.
            if (string.Equals(call.CalledType, TelnyxApiClient, StringComparison.Ordinal) &&
                string.Equals(call.CalledMethod, "PostCallActionAsync", StringComparison.Ordinal) &&
                method.Texts.Contains("transfer", StringComparer.Ordinal))
            {
                yield return TelnyxTransfer;
            }

            if (string.Equals(call.CalledMethod, "ExecuteActionAsync", StringComparison.Ordinal) &&
                method.TypeName.Contains(".Telnyx.", StringComparison.Ordinal) &&
                method.Texts.Contains("transfer", StringComparer.Ordinal))
            {
                yield return TelnyxTransfer;
            }
        }

        if (string.Equals(method.TypeName, AsteriskTelephonyProviderBase, StringComparison.Ordinal))
        {
            if (method.Texts.Contains("channels", StringComparer.Ordinal) && method.Calls.Any(call => string.Equals(call.CalledMethod, "get_Post", StringComparison.Ordinal)))
            {
                yield return AsteriskOriginate;
            }

            if (method.Texts.Contains("channels/{callId}/continue", StringComparer.Ordinal))
            {
                yield return AsteriskContinue;
            }
        }
    }
}
