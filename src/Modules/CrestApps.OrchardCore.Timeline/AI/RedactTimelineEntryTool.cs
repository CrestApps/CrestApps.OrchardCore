using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Timeline.AI;

/// <summary>
/// Redacts one timeline entry as the timeline card's Redact button does (<c>TimelineController.Redact</c>): it needs
/// <see cref="TimelinePermissions.RedactTimelineEntries"/> and the right to read the entry on its record, and goes
/// through <see cref="ITimelineService.RedactAsync"/>, which empties the text and marks who redacted it and when; with
/// Attachments on, the entry's files are deleted with it. The entry stays on the timeline. It can't be undone, so the
/// tool asks for approval.
/// </summary>
internal sealed class RedactTimelineEntryTool : TimelineAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "redactTimelineEntry";

    /// <summary>
    /// What the tool says when the user may not redact entries at all.
    /// </summary>
    public const string NotAllowed = "Nothing was redacted: the user may not redact timeline entries.";

    /// <summary>
    /// What the tool says when the entry doesn't exist or the user may not read it.
    /// </summary>
    public const string NotFound = "Nothing was redacted: no timeline entry the user may read has that id. Use getTimeline to find the entry's id.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "entryId": {
          "type": "string",
          "description": "The entry's id, from getTimeline (items[].id)."
        }
      },
      "required": ["entryId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Redacts one timeline entry, as the Redact button on a record's timeline does: its text and its files are removed for good, and the entry stays with a mark of who redacted it and when. Use it to remove personal data or text written by mistake. It can't be undone. Find the entry's id with getTimeline, and redact only an entry the user named.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (services.GetService<IAuthorizationService>() is not { } authorization
            || !await authorization.AuthorizeAsync(user, TimelinePermissions.RedactTimelineEntries))
        {
            return NotAllowed;
        }

        if (Read(arguments, "entryId") is not { } entryId)
        {
            return "Nothing was redacted: give the entry's id. Use getTimeline to find it.";
        }

        var timeline = services.GetRequiredService<ITimelineService>();

        // As on the page, redacting needs the right to read the entry; an entry the user may not read is answered as one
        // that does not exist.
        if (await timeline.FindAsync(entryId, cancellationToken) is not { } entry
            || !await services.GetRequiredService<ITimelineAccessService>().CanViewAsync(user, entry.Subject, entry.Visibility, cancellationToken))
        {
            return NotFound;
        }

        var record = await DescribeRecordAsync(services, entry.Subject, cancellationToken);

        if (entry.RedactedUtc is not null)
        {
            return Json(new
            {
                redacted = false,
                entryId = entry.ItemId,
                record,
                redactedAt = await LocalAsync(services, entry.RedactedUtc),
                message = "Nothing was redacted: the entry was already redacted.",
            });
        }

        // The files go with the entry where the Attachments feature, which keeps them, is on.
        var files = services.GetService<IAttachmentService>() is null ? 0 : entry.AttachmentIds?.Count ?? 0;
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var session = services.GetRequiredService<YesSqlSession>();
        var result = await timeline.RedactAsync(entry.ItemId, string.IsNullOrEmpty(userId) ? default : new PartyRef(PartyKinds.User, userId), cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was redacted: " + string.Join(" ", result.Errors);
        }

        // Committed now, so the answer reports a stored redaction whatever commits the chat's unit of work.
        try
        {
            await session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            await session.CancelAsync();

            return "Nothing was redacted: something saved earlier in this message conflicted with a change made at the same moment. Ask again in your next message.";
        }

        var stored = result.Entry ?? entry;

        return Json(new
        {
            redacted = true,
            entryId = stored.ItemId,
            record,
            kind = stored.Kind,
            redactedAt = await LocalAsync(services, stored.RedactedUtc),
            filesRemoved = files,
            message = files > 0
                ? $"The entry's text and its {files} file(s) were removed. The entry stays on the timeline, marked as redacted by the user."
                : "The entry's text was removed. The entry stays on the timeline, marked as redacted by the user.",
        });
    }
}
