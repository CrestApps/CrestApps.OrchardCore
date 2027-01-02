using CrestApps.OrchardCore.Surveys.Core;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Drivers;
using CrestApps.OrchardCore.Surveys.Migrations;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.Surveys;

/// <summary>
/// Registers the runtime of Surveys: the response service, the runner pages, the responses pages, the ending renderer
/// and the deadline and upkeep tasks.
/// </summary>
public sealed class RuntimeStartup : StartupBase
{
    // The signed-in respondent's own responses (SurveyRunnerController.My).
    private const string MyResponsesPath = "/surveys/my";

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(SurveyDeadlineWork.CollectionName));
        services.AddDataMigration<SurveysRuntimeMigrations>();
        services.AddSurveysRuntime();
        services.AddHttpContextAccessor();
        services.AddSurveyEndingRenderer<LiquidSurveyEndingRenderer>();

        // Always registered, so a survey that requires a CAPTCHA fails closed when the reCAPTCHA feature is off.
        services.AddSurveyAccessRule<CaptchaRule>();
        services.TryAddScoped<SurveyRespondentIdentityFactory>();
        services.TryAddScoped<SurveyErrorMessages>();
        services.TryAddScoped<SurveyRunnerShapes>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ILoginFormEvent, SurveyResumeCookiesLoginEvent>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ILogoutFormEvent, SurveyResumeCookiesLogoutEvent>());
        services.TryAddScoped<SurveyResponseRowActions>();
        services.AddDisplayDriver<SurveyResponse, SurveyResponseDisplayDriver>();
        services.AddJob<SurveyDeadlineJob>(SurveyDeadlineJob.Name, SurveyDeadlineJob.Describe)
            .ReplaceBackgroundTask(SurveyDeadlineJob.Name, "CrestApps.OrchardCore.Surveys.Services.SurveyDeadlineBackgroundTask");
        services.AddJob<SurveyMaintenanceJob>(SurveyMaintenanceJob.Name, SurveyMaintenanceJob.Describe)
            .ReplaceBackgroundTask(SurveyMaintenanceJob.Name, "CrestApps.OrchardCore.Surveys.Services.SurveyMaintenanceBackgroundTask");
    }

    /// <inheritdoc />
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The respondent pages carry tokens in their addresses (collector and invitation links), so no page under /s
        // tells another site where the visitor came from. They also show answers, piped texts and scores (the ending,
        // the review, the totals), so no browser cache, back-forward cache or shared proxy keeps them for the next
        // person at a kiosk or shared computer; the same goes for the signed-in user's own list. Set as the response
        // starts, so it wins over site defaults. Search engines don't index them either.
        app.Use(next => context =>
        {
            var path = context.Request.Path;

            if (path.StartsWithSegments(SurveyResumeCookies.RespondentPath, StringComparison.OrdinalIgnoreCase)
                || path.StartsWithSegments(MyResponsesPath, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["Referrer-Policy"] = "no-referrer";
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.Headers.Pragma = "no-cache";

                    // Links and tokens of respondent pages never belong in a search index.
                    context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
    }
}
