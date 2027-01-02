using System.Text;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Services;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Gives the rules in the files that come with this assembly.
/// </summary>
public sealed class EmbeddedOutboundRuleSetProvider : IOutboundRuleSetProvider
{
    private const string Prefix = "RuleData/";

    // The files never change while the process runs, and every site of it uses the same ones.
    private static readonly Lazy<OutboundRuleSet> _ruleSet = new(() => OutboundRuleSetReader.Read(ReadFiles()));

    /// <inheritdoc/>
    public OutboundRuleSet GetRuleSet()
        => _ruleSet.Value;

    /// <summary>
    /// Returns the files by their path.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ReadFiles()
    {
        var assembly = typeof(EmbeddedOutboundRuleSetProvider).Assembly;
        var files = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var name in assembly.GetManifestResourceNames())
        {
            // A build on Windows names the folders with its own separator.
            var path = name.Replace('\\', '/');

            if (!path.StartsWith(Prefix, StringComparison.Ordinal) || path.EndsWith(".schema.json", StringComparison.Ordinal))
            {
                continue;
            }

            using var reader = new StreamReader(assembly.GetManifestResourceStream(name), Encoding.UTF8);
            files.Add(path[Prefix.Length..], reader.ReadToEnd());
        }

        return files;
    }
}
