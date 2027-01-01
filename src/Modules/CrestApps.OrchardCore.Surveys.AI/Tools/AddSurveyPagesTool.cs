using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Drafts more pages of a survey and adds them to its draft, so a large survey is written a few pages at a time. The
/// survey is never published by the tool.
/// </summary>
public sealed class AddSurveyPagesTool : SurveysAIToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name, as create_survey_draft or list_surveys gives it, or its id." },
            "instructions": { "type": "string", "description": "What the new pages ask, in order: the questions with every choice, which are required, and when each page, question or choice shows. Or the part of a document they come from. At most five pages at a time." }
          },
          "required": ["survey", "instructions"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.AddSurveyPages;

    /// <inheritdoc />
    public override string Description => "Drafts the next pages of a survey, poll or quiz from instructions or a document and adds them after the last page of its draft. Use it to write a large survey in parts, a few pages at a time: rules of the new pages may read the answers of the pages already there. Call it again for the pages after that, one call at a time. designer in the answer is the address of the survey designer: give it to the user as a link. A designer that is open already shows the new pages only once that address is opened again. problems lists what is left to fix in the whole draft. notAdded lists what was written but left out because the survey has its own: tell the user, who can change it in the designer. It never publishes the survey; tell the user to review and publish it.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<SurveyDraftAssistant>().AddPagesAsync(arguments.GetAuthorizedRecord<Survey>(), Read(arguments, "instructions"), cancellationToken);

        return DescribeDraft(services, result);
    }
}
