using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The names of the users who scheduled, paused and canceled follow-ups. A follow-up keeps their ids, so it shows the name
/// they have now.
/// </summary>
public sealed class FollowUpUserNames
{
    private readonly UserManager<IUser> _userManager;
    private readonly IDisplayNameProvider _displayNames;
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpUserNames"/> class.
    /// </summary>
    /// <param name="userManagers">The user manager, when the Users feature is on; none otherwise.</param>
    /// <param name="displayNames">The display name provider, when a feature registers one; none otherwise.</param>
    public FollowUpUserNames(IEnumerable<UserManager<IUser>> userManagers, IEnumerable<IDisplayNameProvider> displayNames)
    {
        _userManager = userManagers.FirstOrDefault();
        _displayNames = displayNames.LastOrDefault();
    }

    /// <summary>
    /// Gets a user's name.
    /// </summary>
    /// <param name="userId">The user's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The name, or <see langword="null"/> for no id and for a user that is gone.</returns>
    public async Task<string> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || _userManager is null)
        {
            return null;
        }

        if (!_names.TryGetValue(userId, out var name))
        {
            if (await _userManager.FindByIdAsync(userId) is { } user)
            {
                name = _displayNames is null ? null : await _displayNames.GetAsync(user, cancellationToken);
                name = string.IsNullOrWhiteSpace(name) ? user.UserName : name;
            }

            _names[userId] = name;
        }

        return name;
    }
}
