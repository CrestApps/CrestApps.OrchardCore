using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// The person who runs the move. A run does for them only what they may do by hand.
/// </summary>
internal sealed class MoodleMover
{
    private readonly UserManager<IUser> _users;
    private readonly IUserClaimsPrincipalFactory<IUser> _principals;
    private readonly Dictionary<string, ClaimsPrincipal> _known = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMover"/> class.
    /// </summary>
    /// <param name="users">The users.</param>
    /// <param name="principals">Makes their principals.</param>
    public MoodleMover(UserManager<IUser> users, IUserClaimsPrincipalFactory<IUser> principals)
    {
        _users = users;
        _principals = principals;
    }

    /// <summary>
    /// Gets the principal of the person.
    /// </summary>
    /// <param name="userId">The user who started the run.</param>
    /// <returns>The principal, or <see langword="null"/> when the user is gone.</returns>
    public async Task<ClaimsPrincipal> GetAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        if (!_known.TryGetValue(userId, out var principal))
        {
            _known[userId] = principal = await LearningUserPrincipals.CreateAsync(_users, _principals, userId);
        }

        return principal;
    }
}
