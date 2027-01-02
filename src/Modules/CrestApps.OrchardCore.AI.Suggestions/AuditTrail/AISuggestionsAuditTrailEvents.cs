using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.AuditTrail;

/// <summary>
/// The Audit Trail events of AI suggestions: a person's decision on a suggestion
/// (accepted, rejected or undone) and a suggestion applied on its own. Writing a suggestion is not an audit event; the
/// suggestion keeps who asked for it.
/// </summary>
internal sealed class AISuggestionsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "AISuggestions";
    public const string Decided = "AISuggestionDecided";

    public void Configure(AuditTrailOptions options)
    {
        options.For<AISuggestionsAuditTrailEvents>(CategoryName, S => S["AI suggestions"])
            .WithEvent(Decided, S => S["AI suggestion decided"], S => S["An AI suggestion was accepted, rejected, undone or applied on its own."], enableByDefault: true);
    }
}
