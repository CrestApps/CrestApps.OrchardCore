using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Tells the people who manage assets that something ends soon, one notice each: the administrators and the users of the
/// roles that grant Manage assets. Then tells the observers.
/// </summary>
internal sealed class AssetExpiryAnnouncer
{
    private readonly IFollowUpNoticeSender _sender;
    private readonly IEnumerable<IAssetExpiryObserver> _observers;
    private readonly UserManager<IUser> _users;
    private readonly IRoleService _roles;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public AssetExpiryAnnouncer(
        IFollowUpNoticeSender sender,
        IEnumerable<IAssetExpiryObserver> observers,
        ILogger<AssetExpiryAnnouncer> logger,
        IStringLocalizer<AssetExpiryAnnouncer> stringLocalizer,
        UserManager<IUser> users = null,
        IRoleService roles = null)
    {
        _sender = sender;
        _observers = observers;
        _users = users;
        _roles = roles;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends the notice of a step to everyone, then tells the observers.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="notice">What the notice says.</param>
    /// <param name="tell">Tells one observer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of the step.</returns>
    public async Task<FollowUpStepResult> AnnounceAsync(FollowUp followUp, (string Subject, string Summary, string Text) notice, Func<IAssetExpiryObserver, Task> tell, CancellationToken cancellationToken)
    {
        var told = 0;
        var failed = 0;

        foreach (var user in await PermissionHolders.ListUsersAsync(_users, _roles, AssetsPermissions.ManageAssets))
        {
            if (user is not User { IsEnabled: true } recipient)
            {
                continue;
            }

            try
            {
                // The sender writes to the recipient of the follow-up it is given, and the stored one has none: it is
                // about everyone who manages assets when the step goes out.
                var sent = await _sender.SendAsync(new FollowUpNotice
                {
                    FollowUp = new FollowUp
                    {
                        ItemId = followUp.ItemId,
                        Kind = followUp.Kind,
                        Subject = followUp.Subject,
                        Recipient = new PartyRef(PartyKinds.User, recipient.UserId),
                        Data = followUp.Data,
                    },
                    Subject = notice.Subject,
                    Summary = notice.Summary,
                    Text = notice.Text,
                }, cancellationToken);

                if (sent)
                {
                    told++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The others are still told, and are not told again because of this one.
                failed++;
                _logger.LogError(exception, "The notice of the follow-up {FollowUpId} could not be sent to a user.", followUp.ItemId);
            }
        }

        if (told == 0 && failed > 0)
        {
            return FollowUpStepResult.Retry(S["The notices could not be sent."]);
        }

        foreach (var observer in _observers)
        {
            try
            {
                await tell(observer);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An observer of the follow-up {FollowUpId} failed.", followUp.ItemId);
            }
        }

        return told > 0 ? FollowUpStepResult.Sent() : FollowUpStepResult.Skipped(S["Nobody who manages assets could be told."]);
    }
}
