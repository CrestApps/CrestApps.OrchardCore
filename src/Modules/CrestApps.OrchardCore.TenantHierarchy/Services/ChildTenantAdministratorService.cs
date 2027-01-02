using System.Globalization;
using System.Net;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Invites the first local administrator of a child tenant: the broker makes the account and the link in the child tenant, and
/// the parent sends the e-mail. The link is in the e-mail only.
/// </summary>
public sealed class ChildTenantAdministratorService
{
    private const int MaxNameLength = 200;

    private readonly ChildTenantManager _manager;
    private readonly ITenantHierarchyBroker _broker;
    private readonly ChildTenantEntryStore _entryStore;
    private readonly ITemplatedEmailSender _emailSender;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantAdministratorService"/> class.
    /// </summary>
    /// <param name="manager">The child tenant manager, whose locks and activity log it uses.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="entryStore">The registry of child tenants.</param>
    /// <param name="emailSender">Sends the invitation.</param>
    /// <param name="siteService">The settings of the parent.</param>
    /// <param name="localClock">Gives times in the time zone of the parent.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChildTenantAdministratorService(
        ChildTenantManager manager,
        ITenantHierarchyBroker broker,
        ChildTenantEntryStore entryStore,
        ITemplatedEmailSender emailSender,
        ISiteService siteService,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<ChildTenantAdministratorService> stringLocalizer)
    {
        _manager = manager;
        _broker = broker;
        _entryStore = entryStore;
        _emailSender = emailSender;
        _siteService = siteService;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets a value indicating whether the parent can send e-mail.
    /// </summary>
    public bool CanSend => _emailSender.CanSend;

    /// <summary>
    /// Invites the first administrator of a child tenant.
    /// </summary>
    /// <param name="entryId">The registry entry identifier.</param>
    /// <param name="request">The person.</param>
    /// <param name="again">Whether someone who was sent a link that still works gets a new one.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TenantHierarchyResult> InviteAsync(string entryId, ChildAdministratorRequest request, bool again, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return _manager.WithChildAsync(entryId, info => InviteLockedAsync(info, request, again, cancellationToken));
    }

    private async Task<TenantHierarchyResult> InviteLockedAsync(ChildTenantInfo info, ChildAdministratorRequest request, bool again, CancellationToken cancellationToken)
    {
        var entryId = info.Entry.EntryId;
        var known = info.Entry.Administrator;
        var email = request.Email?.Trim();

        if (known?.AcceptedUtc is not null)
        {
            return again
                ? TenantHierarchyResult.Failure(S["{0} accepted the invitation already. The people of the site manage its accounts from now on.", known.Email])
                : TenantHierarchyResult.Success;
        }

        if (!EmailAddresses.IsValid(email))
        {
            return TenantHierarchyResult.Failure(S["Enter a valid e-mail address."]);
        }

        if (request.Name?.Length > MaxNameLength)
        {
            return TenantHierarchyResult.Failure(S["The name can be at most {0} characters long.", MaxNameLength]);
        }

        if (!again && known is { IsSent: true } && known.ExpiresUtc > _clock.UtcNow && string.Equals(known.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            return TenantHierarchyResult.Success;
        }

        // Said before the link is replaced, so one that was sent earlier keeps working.
        if (!_emailSender.CanSend)
        {
            return TenantHierarchyResult.Failure(S["This site can't send e-mail. Set up e-mail first."]);
        }

        var invitation = await _broker.InviteChildAdministratorAsync(entryId, email, cancellationToken);

        if (!invitation.Result.Succeeded)
        {
            return invitation.Result;
        }

        var administrator = new ChildTenantAdministrator
        {
            UserId = invitation.UserId,
            Name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim(),
            Email = email,
            InvitedUtc = _clock.UtcNow,
            ExpiresUtc = invitation.ExpiresUtc,
        };

        if (invitation.IsAccepted)
        {
            // The parent could not be told when it happened.
            administrator.Name = known?.Name;
            administrator.Email = known?.Email ?? email;
            administrator.IsSent = true;
            administrator.AcceptedUtc = _clock.UtcNow;
            await SaveAsync(entryId, administrator);

            return again
                ? TenantHierarchyResult.Failure(S["{0} accepted the invitation already. The people of the site manage its accounts from now on.", administrator.Email])
                : TenantHierarchyResult.Success;
        }

        // Kept before the e-mail goes out: when the application stops now, the page says that the e-mail was not sent.
        await SaveAsync(entryId, administrator);
        administrator.IsSent = await SendAsync(info, administrator, invitation.Url, cancellationToken);
        var entry = await SaveAsync(entryId, administrator);

        await _manager.RecordAsync(
            HierarchyAuditEventNames.AdministratorInvited,
            entry,
            administrator.IsSent ? administrator.Email : S["{0} (the e-mail could not be sent)", administrator.Email].Value);

        return administrator.IsSent
            ? TenantHierarchyResult.Success
            : TenantHierarchyResult.Failure(S["The e-mail to {0} could not be sent. Check the e-mail settings and send it again.", administrator.Email]);
    }

    private async Task<ChildTenantEntry> SaveAsync(string entryId, ChildTenantAdministrator administrator)
    {
        // Saving the session lets go of the entry.
        var entry = await _entryStore.FindByEntryIdAsync(entryId);
        entry.Administrator = administrator;
        await _entryStore.SaveAsync(entry);
        await _entryStore.SaveChangesAsync();

        return entry;
    }

    private async Task<bool> SendAsync(ChildTenantInfo info, ChildTenantAdministrator administrator, string url, CancellationToken cancellationToken)
    {
        var siteName = (await _siteService.GetSiteSettingsAsync()).SiteName;
        var expiresOn = (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(administrator.ExpiresUtc, DateTimeKind.Utc))).DateTime;

        return await _emailSender.SendAsync(
            new TemplatedEmail
            {
                Kind = TenantHierarchyEmails.AdministratorInvitation,
                To = administrator.Email,
                Reference = info.Entry.EntryId,
            },
            _ => Task.FromResult(BuildContent(info, administrator, url, siteName, expiresOn)),
            cancellationToken);
    }

    private TemplatedEmailContent BuildContent(ChildTenantInfo info, ChildTenantAdministrator administrator, string url, string senderName, DateTime expiresOn)
    {
        var expires = expiresOn.ToString("D", CultureInfo.CurrentCulture);
        string greeting = string.IsNullOrEmpty(administrator.Name) ? S["Hello,"] : S["Hello {0},", administrator.Name];
        string[] lines =
        [
            greeting,
            S["Your site {0} is ready at {1}.", info.Entry.DisplayName, info.Address],
            S["Choose a password to become its administrator. The link works once, until {0}.", expires],
        ];
        string action = S["Choose a password"];
        string closing = S["If you did not expect this e-mail, ignore it. Nobody can sign in with your address until a password is chosen."];

        return new TemplatedEmailContent
        {
            Subject = string.IsNullOrWhiteSpace(senderName)
                ? S["Your site {0} is ready", info.Entry.DisplayName]
                : S["{0}: your site {1} is ready", senderName, info.Entry.DisplayName],
            Text = string.Join("\n\n", [.. lines, url, closing]),
            Html = string.Concat(lines.Select(line => $"<p>{WebUtility.HtmlEncode(line)}</p>"))
                + $"<p><a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(action)}</a></p>"
                + $"<p>{WebUtility.HtmlEncode(closing)}</p>",
            Values = new Dictionary<string, string>
            {
                ["InvitationUrl"] = url,
                ["SiteName"] = info.Entry.DisplayName,
                ["SiteAddress"] = info.Address,
                ["Name"] = administrator.Name ?? string.Empty,
                ["ExpiresOn"] = expires,
            },
        };
    }
}
