using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using YesSql;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Reads the calls of tools from the audit trail.
/// </summary>
internal static class AuditedCalls
{
    private const string Category = "AITools";

    public static async Task<IReadOnlyList<AuditedCall>> ReadAsync(IServiceProvider services)
    {
        var events = await services.GetRequiredService<ISession>()
            .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Category == Category, collection: AuditTrailEvent.Collection)
            .OrderBy(index => index.Id)
            .ListAsync();

        // An event about tools that were not offered names no tool that was called.
        return
        [
            .. events
                .Select(entry => (entry.UserName, Data: ((JsonObject)entry.Properties)["AIToolAuditData"]))
                .Where(entry => entry.Data?["ToolName"] is not null && entry.Data["Outcome"]?.GetValue<string>() != "NotOffered")
                .Select(entry => new AuditedCall(entry.Data["ToolName"].GetValue<string>(), entry.UserName, entry.Data["Outcome"]?.GetValue<string>())),
        ];
    }
}
