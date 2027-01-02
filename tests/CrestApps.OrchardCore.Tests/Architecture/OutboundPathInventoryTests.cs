using System.Text;
using CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Keeps the list of outbound paths complete: every method that places or transfers a call, sends a text or takes a
/// carrier's HTTP client is in <c>OutboundPaths/outbound-paths.txt</c>, with the row of table 2.2 of
/// <c>docs/engineering/big-bets/07-call-simulation-and-calling-rules.md</c> it belongs to. A new way to reach a person
/// fails here until it is reviewed, because it has to ask the outbound rules first.
/// </summary>
public sealed class OutboundPathInventoryTests
{
    private static readonly Lazy<IReadOnlyList<OutboundPathSite>> _sites = new(OutboundPathInventory.FindSites);

    private static readonly Lazy<OutboundPathList> _list = new(OutboundPathList.Read);

    [Fact]
    public void TheReviewedList_CanBeRead()
    {
        // Assert
        Assert.True(_list.Value.Errors.Count == 0, BuildMessage("These lines of outbound-paths.txt can't be read:", _list.Value.Errors));
    }

    [Fact]
    public void TheInventory_FindsTheKnownNumberOfCarrierCalls()
    {
        // Act
        var telnyx = _sites.Value.Count(site => site.Primitive == OutboundPathInventory.TelnyxOriginate);
        var asterisk = _sites.Value.Count(site => site.Primitive == OutboundPathInventory.AsteriskOriginate);

        // Assert
        // A floor, so a discovery that no longer finds anything can't pass.
        Assert.True(telnyx >= 15, $"Only {telnyx} methods that create a call through Telnyx were found; the scan no longer finds them.");
        Assert.True(asterisk >= 5, $"Only {asterisk} methods that create a channel through Asterisk were found; the scan no longer finds them.");
    }

    [Fact]
    public void EveryMethodThatReachesACarrier_IsInTheReviewedList()
    {
        // Act
        var added = _sites.Value
            .Where(site => !_list.Value.Sites.ContainsKey(site))
            .Select(site => $"site | {site} | (rows)")
            .ToList();

        // Assert
        Assert.True(added.Count == 0, BuildMessage(
            "These methods reach a carrier and are not in tests/CrestApps.OrchardCore.Tests/Architecture/OutboundPaths/outbound-paths.txt. " +
            "Every call and text asks the outbound rules first (IOutboundRulesGate) and hands its permit to the adapter. " +
            "Once that is so, add the line with the row of table 2.2 it belongs to:",
            added));
    }

    [Fact]
    public void EveryReviewedSite_StillExists()
    {
        // Arrange
        var sites = _sites.Value.ToHashSet();

        // Act
        var stale = _list.Value.Sites.Keys
            .Where(site => !sites.Contains(site))
            .Select(site => site.ToString())
            .ToList();

        // Assert
        Assert.True(stale.Count == 0, BuildMessage("These methods no longer reach a carrier this way. Delete their lines from outbound-paths.txt:", stale));
    }

    [Fact]
    public void EveryEntryOfAPath_ExistsInItsAssembly()
    {
        // Arrange
        var assemblies = OutboundPathInventory.ProductAssemblies();
        var methods = _list.Value.Entries
            .Select(entry => entry.AssemblyName)
            .Distinct(StringComparer.Ordinal)
            .Where(assemblies.ContainsKey)
            .ToDictionary(name => name, name => CompiledMethodReader.ReadDeclaredMethods(assemblies[name]), StringComparer.Ordinal);

        // Act
        var missing = _list.Value.Entries
            .Where(entry => !methods.TryGetValue(entry.AssemblyName, out var declared) || !declared.Contains(entry.Method))
            .Select(entry => $"{entry.AssemblyName} | {entry.Method}")
            .ToList();

        // Assert
        Assert.True(missing.Count == 0, BuildMessage("These entries of outbound-paths.txt are not in their assembly. Name the method the path is entered through now:", missing));
    }

    [Fact]
    public void EveryRowOfThePathTable_IsCovered()
    {
        // Arrange
        var covered = _list.Value.Sites.Values
            .Concat(_list.Value.Entries.Select(entry => entry.Rows))
            .SelectMany(rows => rows)
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var missing = OutboundPathList.Rows
            .Where(row => !covered.Contains(row) && row is not ("V2" or "V3"))
            .ToList();

        // Assert
        // V2 and V3 start in the soft phone's script: tests/js/soft-phone/outbound-path-inventory.test.js lists them.
        Assert.True(missing.Count == 0, BuildMessage("These rows of table 2.2 have no line in outbound-paths.txt:", missing));
    }

    [Theory]
    [InlineData("site | A | T | M | sms-service | V99")]
    [InlineData("site | A | T | M | sms-service | no contact:")]
    [InlineData("site | A | T | M | V1")]
    [InlineData("entry | A | T | M | no contact: reads a number")]
    public void ALineWithoutARow_IsAnError(string line)
    {
        // Act
        var list = OutboundPathList.Parse([line]);

        // Assert
        Assert.Single(list.Errors);
    }

    [Fact]
    public void ACallInAnAsyncLambda_IsCountedForTheMethodThatDeclaresIt()
    {
        // Act
        var sites = CompiledMethodReader.Read(typeof(OutboundPathInventoryTests).Assembly.Location)
            .Where(method => method.TypeName == typeof(OutboundPathSample).FullName)
            .Where(method => OutboundPathInventory.FindPrimitives(method).Any())
            .Select(method => method.MethodName)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.Contains(nameof(OutboundPathSample.SendFromALambdaAsync), sites);
    }

    private static string BuildMessage(string header, IEnumerable<string> lines)
    {
        var message = new StringBuilder().AppendLine(header);

        foreach (var line in lines.Order(StringComparer.Ordinal))
        {
            message.Append("    ").AppendLine(line);
        }

        return message.ToString();
    }
}
