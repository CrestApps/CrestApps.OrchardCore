using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// Lists the people an activity load would load, so the outbound rules can say ahead of time who would be refused. It
/// uses the load's own preview: the same filters and the same exclusions, and nothing is stored.
/// </summary>
public sealed class ActivityLoadPreviewSource : IOutboundPreviewSource
{
    /// <summary>
    /// The key of the activity loads.
    /// </summary>
    public const string SourceKey = "activity-load";

    private readonly ICatalog<OmnichannelActivityBatch> _batches;
    private readonly DefaultContactActivityBatchLoader _loader;
    private readonly IEnumerable<IActivityDialerContributor> _dialers;
    private readonly ICatalog<OmnichannelChannelEndpoint> _endpoints;
    private readonly ActivityOutboundRequests _requests;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityLoadPreviewSource"/> class.
    /// </summary>
    /// <param name="batches">The activity loads.</param>
    /// <param name="loader">Finds who a load would load.</param>
    /// <param name="dialers">Know what the dialer asks the rules.</param>
    /// <param name="endpoints">The addresses calls and texts come from.</param>
    /// <param name="requests">Writes what an activity asks the rules.</param>
    /// <param name="phoneNumbers">Reads phone numbers.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The request a link is made for.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ActivityLoadPreviewSource(
        ICatalog<OmnichannelActivityBatch> batches,
        DefaultContactActivityBatchLoader loader,
        IEnumerable<IActivityDialerContributor> dialers,
        ICatalog<OmnichannelChannelEndpoint> endpoints,
        ActivityOutboundRequests requests,
        IPhoneNumberService phoneNumbers,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        IStringLocalizer<ActivityLoadPreviewSource> stringLocalizer)
    {
        _batches = batches;
        _loader = loader;
        _dialers = dialers;
        _endpoints = endpoints;
        _requests = requests;
        _phoneNumbers = phoneNumbers;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => SourceKey;

    /// <inheritdoc/>
    public async Task<OutboundPreviewSubject> FindAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.ManageActivityBatches) ||
            await _batches.FindByIdAsync(id, cancellationToken) is not { } batch)
        {
            return null;
        }

        return new OutboundPreviewSubject(
            batch.DisplayText,
            _httpContextAccessor.HttpContext is { } context
                ? _linkGenerator.GetPathByAction(context, "Index", "ActivityBatches", new { area = OmnichannelConstants.Features.Managements })
                : null);
    }

    /// <inheritdoc/>
    public async Task<OutboundPreviewPage> GetPageAsync(string id, string cursor, int size, CancellationToken cancellationToken = default)
    {
        if (await _batches.FindByIdAsync(id, cancellationToken) is not { } stored)
        {
            return new OutboundPreviewPage { Problem = S["This activity load was deleted."] };
        }

        // The load is read on a copy, which is never saved: reading it counts on it.
        var batch = stored.Clone();

        batch.ResetLoadCounts();
        batch.LoadCursor = null;

        if (TryReadCursor(cursor, out var afterDocumentId, out var loaded))
        {
            batch.LoadCursor = afterDocumentId;
            batch.TotalLoaded = loaded;
        }

        var found = new List<(ContentItem Contact, OmnichannelActivity Activity)>();
        string next = null;
        var context = new ActivityBatchLoadContext(batch, loaderId: null, loaderUserName: null)
        {
            IsPreview = true,
            IsResume = true,
            OnPreviewed = (contact, activity) =>
            {
                found.Add((contact, activity));

                if (found.Count < size)
                {
                    return true;
                }

                next = string.Create(CultureInfo.InvariantCulture, $"{contact.Id}:{batch.TotalLoaded}");

                return false;
            },
        };

        await _loader.LoadAsync(context, cancellationToken);

        if (context.StopReason is not null)
        {
            return new OutboundPreviewPage { Problem = context.StopReason };
        }

        var contacts = new List<OutboundPreviewContact>(found.Count);

        foreach (var (contact, activity) in found)
        {
            // The rules are about calls and texts. Nothing is asked about somebody without a number either: an agent who
            // gets such an activity has nothing to dial.
            if (activity.Channel is not (OmnichannelConstants.Channels.Phone or OmnichannelConstants.Channels.Sms) ||
                string.IsNullOrWhiteSpace(activity.PreferredDestination))
            {
                continue;
            }

            contacts.Add(new OutboundPreviewContact
            {
                Name = contact.DisplayText,
                Request = await CreateRequestAsync(stored, activity, cancellationToken),
            });
        }

        return new OutboundPreviewPage
        {
            Contacts = contacts,
            NextCursor = next,
        };
    }

    private async Task<OutboundContactRequest> CreateRequestAsync(OmnichannelActivityBatch batch, OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        var destination = ReadNumber(activity.PreferredDestination);
        var request = await CreateDialerRequestAsync(batch, activity, destination, cancellationToken)
            ?? await _requests.CreateAsync(activity, GetSourceKey(activity), destination, cancellationToken);
        var endpoint = string.IsNullOrEmpty(activity.ChannelEndpointId)
            ? null
            : await _endpoints.FindByIdAsync(activity.ChannelEndpointId, cancellationToken);

        return request with
        {
            CallerId = ReadNumber(endpoint?.Value),
            AttemptKey = null,

            // The activity doesn't exist, so the decision isn't about it.
            SubjectKind = null,
            SubjectId = null,
            IsRecorded = request.SourceKey == OmnichannelOutboundSources.AIVoice,
        };
    }

    private async Task<OutboundContactRequest> CreateDialerRequestAsync(
        OmnichannelActivityBatch batch,
        OmnichannelActivity activity,
        PhoneNumber destination,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(batch.Source, ActivitySources.Dialer, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return _dialers.FirstOrDefault() is { } dialer
            ? await dialer.CreateContactRequestAsync(activity, batch.DialerProfileId, destination, cancellationToken)
            : null;
    }

    private PhoneNumber ReadNumber(string text)
        => PhoneNumber.TryFromE164(PhoneNumberNormalization.ToE164OrTrimmed(text, _phoneNumbers, OutboundRulesConstants.DefaultCountry), out var number)
            ? number
            : default;

    // An activity an agent works is called or texted by hand.
    private static string GetSourceKey(OmnichannelActivity activity)
        => (activity.Channel, activity.InteractionType) switch
        {
            (OmnichannelConstants.Channels.Sms, ActivityInteractionType.Automated) => OmnichannelOutboundSources.AIText,
            (OmnichannelConstants.Channels.Sms, _) => OutboundNumberCheck.TextSourceKey,
            (_, ActivityInteractionType.Automated) => OmnichannelOutboundSources.AIVoice,
            _ => OutboundNumberCheck.CallSourceKey,
        };

    private static bool TryReadCursor(string cursor, out long documentId, out int loaded)
    {
        documentId = 0;
        loaded = 0;

        var parts = cursor?.Split(':');

        return parts is { Length: 2 } &&
            long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out documentId) &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out loaded);
    }
}
