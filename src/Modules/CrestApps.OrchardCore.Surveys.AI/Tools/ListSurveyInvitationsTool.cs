using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the people on an invitation list with where their invitation stands, as the list's admin page shows them. It
/// never returns a personal link, a token or the response an invitation led to.
/// </summary>
public sealed class ListSurveyInvitationsTool : SurveyDistributionToolBase
{
    private const int DefaultTake = 25;
    private const int MaxTake = 100;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of the invitation list (from listSurveyCollectors)." },
            "survey": { "type": "string", "description": "Instead of collectorId: the survey's technical name or id, when it has exactly one invitation list." },
            "status": { "type": "array", "items": { "type": "string", "enum": ["notSent", "sent", "opened", "started", "completed", "notDelivered", "optedOut", "expired"] }, "description": "Optional. Only the invitations in these states." },
            "skip": { "type": "integer", "description": "Optional. How many to skip, to read the next page." },
            "take": { "type": "integer", "description": "Optional. How many to return, at most 100; 25 by default." }
          },
          "additionalProperties": false
        }
        """);

    private static readonly Dictionary<string, SurveyInvitationStatus> _statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["notSent"] = SurveyInvitationStatus.Pending,
        ["pending"] = SurveyInvitationStatus.Pending,
        ["sent"] = SurveyInvitationStatus.Sent,
        ["opened"] = SurveyInvitationStatus.Opened,
        ["started"] = SurveyInvitationStatus.Started,
        ["completed"] = SurveyInvitationStatus.Completed,
        ["answered"] = SurveyInvitationStatus.Completed,
        ["notDelivered"] = SurveyInvitationStatus.Bounced,
        ["bounced"] = SurveyInvitationStatus.Bounced,
        ["optedOut"] = SurveyInvitationStatus.OptedOut,
        ["expired"] = SurveyInvitationStatus.Expired,
    };

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListSurveyInvitations;

    /// <inheritdoc />
    public override string Description => "Lists the people on an invitation list of a survey whose invitations the user manages: their name and e-mail address, and whether their invitation is not sent yet, sent, opened, started, completed, not delivered, opted out or expired, with when it was sent and how many reminders went out (times in the user's time zone). It never returns personal links.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (_, collector, error) = await FindInvitationListAsync(services, user, arguments, "Nothing was listed", cancellationToken);

        if (collector is null)
        {
            return error;
        }

        var statuses = new List<SurveyInvitationStatus>();

        foreach (var name in ReadStrings(arguments, "status"))
        {
            if (!_statuses.TryGetValue(name, out var status))
            {
                return $"Nothing was listed: '{name}' is not a state of an invitation. Use notSent, sent, opened, started, completed, notDelivered, optedOut or expired.";
            }

            statuses.Add(status);
        }

        var store = services.GetRequiredService<SurveyInvitationStore>();
        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? DefaultTake, 1, MaxTake);
        IReadOnlyList<SurveyInvitation> items;
        int? total = null;

        if (statuses.Count == 0)
        {
            var (count, page) = await store.PageByCollectorAsync(collector.ItemId, skip, take, cancellationToken);
            total = count;
            items = page;
        }
        else
        {
            items = (await store.ListByCollectorAsync(collector.ItemId, statuses.Distinct().ToList(), skip + take, cancellationToken)).Skip(skip).ToList();
        }

        // The page names a person by the name they were invited with, else their address, else their user.
        var userNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var unnamed = items.Where(item => string.IsNullOrWhiteSpace(item.DisplayName) && string.IsNullOrEmpty(item.Email) && !string.IsNullOrEmpty(item.UserId)).Select(item => item.UserId).Distinct(StringComparer.Ordinal).ToList();

        if (unnamed.Count > 0 && services.GetService<IUserSearchService>() is { } userSearch)
        {
            foreach (var found in await userSearch.GetAsync(unnamed, cancellationToken))
            {
                userNames[found.UserId] = found.UserName;
            }
        }

        var rows = new List<object>();

        foreach (var invitation in items)
        {
            rows.Add(new
            {
                id = invitation.ItemId,
                name = string.IsNullOrWhiteSpace(invitation.DisplayName)
                    ? invitation.Email ?? (invitation.UserId is { } userId ? userNames.GetValueOrDefault(userId) ?? userId : "Personal link")
                    : invitation.DisplayName,
                email = invitation.Email,
                isUser = !string.IsNullOrEmpty(invitation.UserId),
                status = StatusName(invitation.Status),
                sent = await LocalTimeAsync(services, invitation.SentUtc),
                remindersSent = invitation.RemindersSent,
                lastReminder = await LocalTimeAsync(services, invitation.LastReminderUtc),
                expires = await LocalTimeAsync(services, invitation.ExpiresUtc),
            });
        }

        return Json(new
        {
            invitationList = new { id = collector.ItemId, name = collector.Name },
            total,
            skip,
            invitations = rows,
            more = total is { } all ? skip + rows.Count < all : rows.Count == take,
        });
    }

    private static string StatusName(SurveyInvitationStatus status)
        => status switch
        {
            SurveyInvitationStatus.Pending => "notSent",
            SurveyInvitationStatus.Sent => "sent",
            SurveyInvitationStatus.Opened => "opened",
            SurveyInvitationStatus.Started => "started",
            SurveyInvitationStatus.Completed => "completed",
            SurveyInvitationStatus.Bounced => "notDelivered",
            SurveyInvitationStatus.OptedOut => "optedOut",
            _ => "expired",
        };
}
