using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The base of the survey distribution tools (collectors, invitation lists and accommodations): reading local times,
/// telling a missing argument from one given empty, and finding the collector or invitation list the user may manage.
/// </summary>
public abstract partial class SurveyDistributionToolBase : SurveysAIToolBase
{
    /// <summary>
    /// Gets whether the model sent an argument, even an empty one.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the argument is there.</returns>
    protected static bool Has(AIFunctionArguments arguments, string name)
        => arguments is not null && arguments.ContainsKey(name);

    /// <summary>
    /// Gets whether an argument the model sent clears a value: null, empty or <c>none</c>.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the argument is there and clears the value.</returns>
    protected static bool Clears(AIFunctionArguments arguments, string name)
        => Has(arguments, name) && (Read(arguments, name) is not { } text || string.Equals(text, "none", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads a date and time the person gave in their own time zone. A value written with an offset or <c>Z</c> names an
    /// instant, which is turned into the person's time zone; any other value is their wall-clock time as it is.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The local time, or <see langword="null"/> with an error when the value isn't a date and time.</returns>
    protected static async Task<(DateTime? Local, string Error)> ReadLocalTimeAsync(IServiceProvider services, AIFunctionArguments arguments, string name)
    {
        var text = Read(arguments, name);

        if (text is null || string.Equals(text, "none", StringComparison.OrdinalIgnoreCase))
        {
            return (null, null);
        }

        if (OffsetPattern().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var instant))
        {
            var localClock = services.GetService<ILocalClock>();

            return localClock is null
                ? (null, $"'{text}' can't be read in the user's time zone; give the local date and time without an offset.")
                : ((await localClock.ConvertToLocalAsync(instant.UtcDateTime)).DateTime, null);
        }

        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var local))
        {
            return (DateTime.SpecifyKind(local, DateTimeKind.Unspecified), null);
        }

        return (null, $"'{text}' is not a date and time; write it as 2026-12-10T09:00 in the user's time zone.");
    }

    /// <summary>
    /// Reads collector variables: an object of names and values, a list of <c>name=value</c> texts, or one text with a
    /// <c>name=value</c> per line.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name.</param>
    /// <returns>The variables, one <c>name=value</c> per line.</returns>
    protected static string ReadVariables(AIFunctionArguments arguments, string name)
    {
        var node = ReadNode(arguments, name);

        return node switch
        {
            JsonObject values => string.Join('\n', values.Select(pair => $"{pair.Key}={ValueText(pair.Value)}")),
            JsonArray lines => string.Join('\n', lines.Select(ValueText)),
            _ => Read(arguments, name)?.Replace(";", "\n", StringComparison.Ordinal),
        };
    }

    /// <summary>
    /// Finds a collector the user may change: managing its survey, and for an invitation list also managing the survey's
    /// invitations.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user.</param>
    /// <param name="collectorId">The collector's id.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was saved".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey and the collector, or the sentence that says why the tool can't go on.</returns>
    protected static async Task<(Survey Survey, SurveyCollector Collector, string Error)> FindCollectorAsync(IServiceProvider services, ClaimsPrincipal user, string collectorId, string refused, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(collectorId))
        {
            return (null, null, $"{refused}: say which collector, by its id (find it with {SurveysAIConstants.Tools.ListSurveyCollectors}).");
        }

        var (survey, collector) = await services.GetRequiredService<SurveyCollectorEditor>().FindManagedCollectorAsync(user, collectorId.Trim(), cancellationToken);

        return collector is null
            ? (null, null, $"{refused}: there is no collector '{collectorId.Trim()}' the user may manage. Find it with {SurveysAIConstants.Tools.ListSurveyCollectors}.")
            : (survey, collector, null);
    }

    /// <summary>
    /// Finds an invitation list the user may manage, by its id, or as the only invitation list of a survey.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user.</param>
    /// <param name="arguments">The arguments, with <c>collectorId</c> or <c>survey</c>.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was sent".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey and the list, or the sentence that says why the tool can't go on.</returns>
    protected static async Task<(Survey Survey, SurveyCollector Collector, string Error)> FindInvitationListAsync(IServiceProvider services, ClaimsPrincipal user, AIFunctionArguments arguments, string refused, CancellationToken cancellationToken)
    {
        var lists = services.GetRequiredService<SurveyInvitationListManager>();
        var collectorId = Read(arguments, "collectorId");

        if (collectorId is null)
        {
            var reference = Read(arguments, "survey");

            if (reference is null)
            {
                return (null, null, $"{refused}: say which invitation list, by its id (find it with {SurveysAIConstants.Tools.ListSurveyCollectors}).");
            }

            var (found, error) = await AuthorizeSurveyAsync(services, user, reference, SurveyOperation.ManageInvitations, refused, cancellationToken);

            if (found is null)
            {
                return (null, null, error);
            }

            var invitationLists = (await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(found.ItemId, cancellationToken))
                .Where(collector => collector.Kind == SurveyCollectorKinds.Invitation)
                .ToList();

            if (invitationLists.Count != 1)
            {
                return (null, null, invitationLists.Count == 0
                    ? $"{refused}: the survey '{found.Name}' has no invitation list. Create one with {SurveysAIConstants.Tools.SaveSurveyInvitationSettings}."
                    : $"{refused}: the survey '{found.Name}' has {invitationLists.Count} invitation lists; say which one by its id (find them with {SurveysAIConstants.Tools.ListSurveyCollectors}).");
            }

            collectorId = invitationLists[0].ItemId;
        }

        var (survey, list) = await lists.FindManagedListAsync(user, collectorId, cancellationToken);

        return list is null
            ? (null, null, $"{refused}: there is no invitation list '{collectorId}' whose invitations the user may manage. Find it with {SurveysAIConstants.Tools.ListSurveyCollectors}.")
            : (survey, list, null);
    }

    /// <summary>
    /// Writes the problems a save found as one sentence.
    /// </summary>
    /// <param name="refused">How the refusal starts, such as "Nothing was saved".</param>
    /// <param name="errors">The problems.</param>
    /// <returns>The sentence.</returns>
    protected static string Refusal(string refused, IEnumerable<SurveyFieldError> errors)
        => $"{refused}: {string.Join(" ", errors.Select(error => error.Message).Distinct(StringComparer.Ordinal))}";

    /// <summary>
    /// Gets the name a tool gives a kind of collector.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>webLink, kiosk, invitationList, embed, or the kind as stored.</returns>
    protected static string KindName(string kind)
        => kind switch
        {
            SurveyCollectorKinds.WebLink => "webLink",
            SurveyCollectorKinds.Kiosk => "kiosk",
            SurveyCollectorKinds.Invitation => "invitationList",
            SurveyCollectorKinds.Embed => "embed",
            _ => kind,
        };

    /// <summary>
    /// Gets whether a collector of a kind has a public link anyone may open: a web link or a kiosk. An invitation list has
    /// only personal links.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    protected static bool HasPublicLink(string kind)
        => kind is SurveyCollectorKinds.WebLink or SurveyCollectorKinds.Kiosk;

    /// <summary>
    /// Describes a collector: its kind, status, window in the user's time zone, limits and the public link of a web link
    /// or kiosk. Never its password, nor the token of an invitation list (whose people get personal links).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="collector">The collector.</param>
    /// <param name="minimumGroupSize">The survey's minimum group size when it is anonymous, else 0.</param>
    /// <returns>The description.</returns>
    protected static async Task<object> DescribeCollectorAsync(IServiceProvider services, Survey survey, SurveyCollector collector, int minimumGroupSize)
    {
        int? completed = null;

        if (services.GetService<SurveyResponseCounter>() is { } counter)
        {
            completed = await counter.CountCompletedAsync(survey.ItemId, collector.ItemId);

            // An anonymous survey's count per collector follows the small-group rule of its results: a count below the
            // minimum group size could tell when one person answered through a small collector.
            if (minimumGroupSize > 0 && completed < minimumGroupSize)
            {
                completed = null;
            }
        }

        return new
        {
            id = collector.ItemId,
            name = collector.Name,
            kind = KindName(collector.Kind),
            status = collector.Status == CollectorStatus.Open ? "open" : "closed",
            isDefault = collector.IsDefault,
            opens = await LocalTimeAsync(services, collector.OpensUtc),
            closes = await LocalTimeAsync(services, collector.ClosesUtc),
            maxResponses = collector.MaxResponses,
            completedResponses = completed,
            hasPassword = !string.IsNullOrEmpty(collector.PasswordHash),
            culture = collector.Culture,
            variables = collector.Variables is { Count: > 0 } variables ? variables : null,
            kioskResetSeconds = collector.Kind == SurveyCollectorKinds.Kiosk ? collector.KioskResetSeconds : (int?)null,
            link = HasPublicLink(collector.Kind) && services.GetService<SurveyLinkService>() is { } links ? links.BuildLink(collector.Token) : null,
            invitationsPage = collector.Kind == SurveyCollectorKinds.Invitation ? AdminPath(services, $"surveys/invitations/{collector.ItemId}") : null,
        };
    }

    /// <summary>
    /// Gets a survey's minimum group size when it is anonymous, else 0.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="survey">The survey.</param>
    /// <returns>The minimum group size.</returns>
    protected static async Task<int> MinimumGroupSizeAsync(IServiceProvider services, Survey survey)
    {
        if (!SurveyAnonymity.IsAnonymous(survey))
        {
            return 0;
        }

        return services.GetService<SurveyAnonymousGroups>() is { } groups
            ? await groups.MinimumGroupSizeAsync(survey)
            : Math.Max(1, survey.Access?.MinimumGroupSize ?? 1);
    }

    private static string ValueText(JsonNode node)
        => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToJsonString() ?? string.Empty;

    [GeneratedRegex(@"\d{2}:\d{2}(:\d{2}(\.\d+)?)?\s*(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetPattern();
}
