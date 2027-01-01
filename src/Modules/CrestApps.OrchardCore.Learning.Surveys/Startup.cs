using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Learning.Surveys.Core;
using CrestApps.OrchardCore.Learning.Surveys.Core.Suggestions;
using CrestApps.OrchardCore.Learning.Surveys.Drivers;
using CrestApps.OrchardCore.Learning.Surveys.Migrations;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Surveys;

/// <summary>
/// Registers the course survey and choice course items.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<LearningSurveysMigrations>();
        services.AddInvariantNumberInputs();
        services.AddLearningSurveysCore();
        services.AddContentPart<CourseSurveyPart>()
            .UseDisplayDriver<CourseSurveyPartDisplayDriver>()
            .UseDisplayDriver<CourseSurveyPartLearnerDisplayDriver>()
            .AddHandler<CourseSurveyPartHandler>();
        services.AddScoped<SurveyCourseSuggestionService>();
        services.AddDisplayDriver<Survey, SurveyCourseSuggestionsDisplayDriver>();
        services.AddDisplayDriver<SurveyEndingContext, SuggestedCoursesDisplayDriver>();
    }
}
