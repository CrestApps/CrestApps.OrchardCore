using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;
using CrestApps.OrchardCore.Learning.Surveys.Deployments;
using CrestApps.OrchardCore.Learning.Surveys.Drivers;
using CrestApps.OrchardCore.Learning.Surveys.Migrations;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Learning.Surveys.Recipes;
using CrestApps.OrchardCore.Learning.Surveys.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Surveys;

/// <summary>
/// Registers training evaluation: the rules, their admin pages and recipe and deployment steps, and the follow-up that
/// invites the learner or their manager to a survey some days after a course is completed.
/// </summary>
[Feature(LearningSurveysConstants.EvaluationsFeature)]
public sealed class EvaluationsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddYesSqlDocumentCatalog<EvaluationRule, EvaluationRuleIndex>(collection: LearningConstants.CollectionName)
            .AddScoped<ICatalogEntryHandler<EvaluationRule>, EvaluationRuleHandler>()
            .AddIndexProvider<EvaluationRuleIndexProvider>()
            .AddDataMigration<EvaluationRuleIndexMigrations>();

        services.AddScoped<EvaluationRuleMatcher>();
        services.AddScoped<IEnrollmentObserver, EvaluationEnrollmentObserver>();
        services.AddFollowUpKind<EvaluationFollowUpHandler>(LearningSurveysConstants.EvaluationFollowUpKind, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<EvaluationsStartup>("Training evaluation");
            kind.Description = LocalizationSource.Create<EvaluationsStartup>("Invites the learner, or the learner's manager, to a survey some days after a course is completed. The days come from the evaluation rules.");
        });

        services.AddSurveyContextKind(LearningSurveyContexts.EvaluationKind, LocalizationSource.Create<EvaluationsStartup>("Training evaluation"));
        services.AddSurveyResponseReader<EvaluationResponseSharing>();
        services.AddScoped<ICourseCompletionLinkProvider, EvaluationResponseSharing>();

        services.AddDisplayDriver<EvaluationRule, EvaluationRuleDisplayDriver>();
        services.AddDisplayDriver<Enrollment, EnrollmentFollowUpsDisplayDriver>();
        services.AddNavigationProvider<EvaluationRulesAdminMenu>();
        services.AddPermissionProvider<EvaluationRulesPermissionProvider>();

        services.AddRecipeExecutionStep<EvaluationRulesStep>();
        services.AddScoped<IRecipeStep, EvaluationRulesRecipeStepSchema>();
        services.AddDeployment<EvaluationRulesDeploymentSource, EvaluationRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<EvaluationRulesDeploymentStep>>();
        services.AddDeploymentStepSchema<EvaluationRulesDeploymentStepSchema>();
    }
}
