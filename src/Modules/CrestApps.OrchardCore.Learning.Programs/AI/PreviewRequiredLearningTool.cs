using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Shows what running a required-training rule now would do, and gives the token the run needs.
/// </summary>
internal sealed class PreviewRequiredLearningTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "previewRequiredLearning";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "rule": { "type": "string", "description": "{{RequiredLearningAIRecords.RuleDescription}}" }
          },
          "required": ["rule"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows what applying a required-training rule now would do, without changing anything: how many people it covers, who it is newly required of with the due date and whether each is enrolled or only told, and who it is no longer required of. Call it before runRequiredLearning and show the result to the user. It returns the previewToken the run needs: it works once, only while the result stays the same, and expires after 10 minutes.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was previewed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (rule, problem) = await RequiredLearningAIRecords.FindRuleAsync(services, AIModuleTools.ReadString(arguments, "rule"), cancellationToken);

        if (rule is null)
        {
            return Refuse(problem);
        }

        var preview = await services.GetRequiredService<IRequiredLearningService>().PreviewRunAsync(rule.ItemId, cancellationToken);

        if (preview.Problem is not null)
        {
            return Refuse(preview.Problem);
        }

        var (token, expiresAt) = RequiredLearningPreviews.IsEmpty(preview)
            ? default
            : await AIActionPreviews.IssueAsync(services, RequiredLearningPreviews.Purpose, RequiredLearningPreviews.Fingerprint(rule, preview), cancellationToken);

        return AIModuleTools.Json(await RequiredLearningPreviews.DescribeAsync(services, rule, preview, token, expiresAt, cancellationToken));
    }
}
