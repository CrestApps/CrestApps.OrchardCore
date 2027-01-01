using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Learning.Recipes;

/// <summary>
/// Imports enrollments with their progress. People are matched by user name; a row whose user is not on this site is
/// reported as a recipe error and skipped. Enrollments keep their ids, so a second import updates them.
/// </summary>
internal sealed class LearningEnrollmentsRecipeStep : NamedRecipeStepHandler
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ILearnerRecordImporter _importer;
    private readonly LearnerUserLookup _userLookup;
    private readonly LearningSecretStore _keyStore;

    internal readonly IStringLocalizer S;

    public LearningEnrollmentsRecipeStep(
        ILearnerRecordImporter importer,
        LearnerUserLookup userLookup,
        LearningSecretStore keyStore,
        IStringLocalizer<LearningEnrollmentsRecipeStep> stringLocalizer)
        : base(LearningConstants.EnrollmentsRecipeStep)
    {
        S = stringLocalizer;
        _importer = importer;
        _userLookup = userLookup;
        _keyStore = keyStore;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        // The enrollment keys travel as hashes, never as the keys themselves; they are kept out of the course content.
        if (context.Step["CourseKeys"] is JsonArray keys)
        {
            foreach (var key in keys.OfType<JsonObject>())
            {
                var courseId = key["CourseId"]?.GetValue<string>();
                var hash = key["Hash"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(courseId) || string.IsNullOrWhiteSpace(hash))
                {
                    context.Errors.Add(S["An enrollment key has no course or no hash; it was skipped."]);

                    continue;
                }

                await _keyStore.SetHashAsync(LearningSecretKinds.EnrollmentKey, courseId, hash);
            }
        }

        if (context.Step["Enrollments"] is not JsonArray rows)
        {
            return;
        }

        foreach (var row in rows.OfType<JsonObject>())
        {
            var userName = row["UserName"]?.GetValue<string>();
            var userId = await _userLookup.FindUserIdAsync(userName);
            var number = row["Number"]?.GetValue<string>() ?? row["ItemId"]?.GetValue<string>();

            if (userId is null)
            {
                context.Errors.Add(S["The user '{0}' of enrollment {1} is not on this site; the enrollment was skipped.", userName, number]);

                continue;
            }

            Enrollment incoming;

            try
            {
                incoming = row.Deserialize<Enrollment>(JsonOptions);
            }
            catch (JsonException exception)
            {
                context.Errors.Add(S["Enrollment {0} could not be read: {1}", number, exception.Message]);

                continue;
            }

            if (incoming is null || string.IsNullOrWhiteSpace(incoming.CourseId))
            {
                context.Errors.Add(S["Enrollment {0} has no course; it was skipped.", number]);

                continue;
            }

            incoming.UserId = userId;

            foreach (var change in incoming.History)
            {
                var actorUserName = row["History"]?.AsArray()?.OfType<JsonObject>()
                    .FirstOrDefault(node => node["ChangedUtc"]?.GetValue<DateTime>() == change.ChangedUtc && node["To"]?.GetValue<string>() == change.To.ToString())?["ActorUserName"]?.GetValue<string>();

                if (actorUserName is not null)
                {
                    change.Actor = await _userLookup.FindUserIdAsync(actorUserName) ?? change.Actor;
                }
            }

            await _importer.ImportAsync(new LearnerRecordImport
            {
                Enrollment = incoming,
                Progress = row["Progress"] is JsonObject progress ? progress.Deserialize<EnrollmentProgress>(JsonOptions) ?? new EnrollmentProgress() : null,
            });
        }
    }
}
