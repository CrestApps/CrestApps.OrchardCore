using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Commerce.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Commerce.AITools;

/// <summary>
/// The base of the seat tools: they act for an admin of the signed-in person's own account, as the Learning seats page of
/// the customer portal does, and only on that account's seat pools (<see cref="LearningSeatsPortal"/>).
/// </summary>
internal abstract class LearningSeatToolBase : LearningToolBase
{
    /// <summary>
    /// The refusal for a person who is no account's admin.
    /// </summary>
    protected const string NotAnAdmin = "Nothing was done: the user is not an admin of a customer account, so they have no seats to manage.";

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <summary>
    /// Finds the pool of the "poolId" argument when it belongs to the account the person administers.
    /// </summary>
    protected static async Task<(LicensePool Pool, string Refusal)> FindPoolAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var portal = services.GetRequiredService<LearningSeatsPortal>();

        if (await portal.FindAdminAccountAsync(user, cancellationToken) is null)
        {
            return (null, NotAnAdmin);
        }

        var poolId = Read(arguments, "poolId");
        var pool = await portal.FindOwnPoolAsync(user, poolId, cancellationToken);

        return pool is null
            ? (null, $"Nothing was done: '{poolId}' is not a seat pool of the user's account. listMyLearningSeats lists them.")
            : (pool, null);
    }

    /// <summary>
    /// Writes the answer of a seat change.
    /// </summary>
    protected static async Task<object> AnswerAsync(IServiceProvider services, LicenseSeatResult result, string success)
    {
        if (!result.Succeeded)
        {
            return "Nothing was done: " + (result.Error ?? "the seat could not be changed.");
        }

        return Json(new
        {
            message = success,
            seat = new
            {
                seatId = result.Seat.ItemId,
                poolId = result.Seat.PoolId,
                state = result.Seat.State.ToString(),
                email = result.Seat.Email,
                given = await LocalAsync(services, result.Seat.GivenUtc),
            },
        });
    }
}

/// <summary>
/// For an account admin in the customer portal: the account's seat pools, the seats left, who holds or was invited to
/// each seat with their progress, and the members without a seat, as the Learning seats page shows them.
/// </summary>
internal sealed class ListMyLearningSeatsTool : LearningSeatToolBase
{
    public const string TheName = "listMyLearningSeats";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "For an admin of the signed-in person's customer account: the account's course seat pools with the seats bought and left, who holds or was invited to each seat with their enrollment status and progress, and the members who have no seat. Only the user's own account.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var portal = services.GetRequiredService<LearningSeatsPortal>();
        var account = await portal.FindAdminAccountAsync(user, cancellationToken);

        if (account is null)
        {
            return NotAnAdmin;
        }

        var model = await portal.BuildAsync(account, cancellationToken);
        var pools = new List<object>();

        foreach (var pool in model.Pools)
        {
            var seats = new List<object>();

            foreach (var row in pool.Seats)
            {
                seats.Add(new
                {
                    seatId = row.Seat.ItemId,
                    holder = row.Name,
                    email = row.Seat.Email,
                    state = row.Seat.State.ToString(),
                    given = await LocalAsync(services, row.Seat.GivenUtc),
                    enrollmentStatus = row.Enrollment?.Status.ToString(),
                    progressPercent = row.Enrollment?.ProgressPercent,
                    completed = await LocalAsync(services, row.Enrollment?.CompletedUtc),
                });
            }

            pools.Add(new
            {
                poolId = pool.Pool.ItemId,
                title = pool.Pool.Title,
                state = pool.Pool.State.ToString(),
                seatsBought = pool.Pool.Seats,
                seatsLeft = pool.Remaining,
                accessDays = pool.Pool.AccessDays,
                seats,
                membersWithoutSeat = pool.MembersWithoutSeat.Select(member => new { userName = member.UserName, email = member.Email }),
            });
        }

        return Json(new
        {
            account = model.AccountName,
            timeZone = await TimeZoneAsync(services),
            pools,
        });
    }
}

/// <summary>
/// Gives a seat of a pool to a member of the account, which enrolls them, as the Give button of the seats page does.
/// </summary>
internal sealed class GiveLearningSeatTool : LearningSeatToolBase
{
    public const string TheName = "giveLearningSeat";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Gives a seat of one of the account's seat pools to a member of the account, which enrolls them in the course. A person holds one seat of a pool; only members of the user's own account can get one.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "poolId": { "type": "string", "description": "The seat pool's id (listMyLearningSeats returns it)." },
            "member": { "type": "string", "description": "The account member's user name, e-mail or user id." }
          },
          "required": ["poolId", "member"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pool, refusal) = await FindPoolAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var account = await services.GetRequiredService<LearningSeatsPortal>().FindAdminAccountAsync(user, cancellationToken);
        var wanted = Read(arguments, "member");
        var member = LearningSeatsPortal.Members(account).FirstOrDefault(candidate =>
            string.Equals(candidate.UserId, wanted, StringComparison.Ordinal) ||
            string.Equals(candidate.UserName, wanted, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(candidate.Email, wanted, StringComparison.OrdinalIgnoreCase));

        if (member is null)
        {
            return $"Nothing was done: '{wanted}' is not a member of the account. Use inviteToLearningSeat to invite someone by e-mail.";
        }

        var result = await services.GetRequiredService<ILicensePoolService>().GiveAsync(pool.ItemId, member.UserId, user.Identity?.Name, cancellationToken);

        return await AnswerAsync(services, result, "The seat has been given; the member is enrolled.");
    }
}

/// <summary>
/// Invites someone by e-mail to the account with a held seat, as the Invite form of the seats page does.
/// </summary>
internal sealed class InviteToLearningSeatTool : LearningSeatToolBase
{
    public const string TheName = "inviteToLearningSeat";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Invites someone by e-mail to the user's customer account with a seat of a pool held for them; they get the seat and the course when they accept. A member already gets the seat at once. The invitation e-mail is sent to them.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "poolId": { "type": "string", "description": "The seat pool's id." },
            "email": { "type": "string", "description": "The e-mail address to invite." }
          },
          "required": ["poolId", "email"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pool, refusal) = await FindPoolAsync(arguments, services, user, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var email = Read(arguments, "email");
        var result = await services.GetRequiredService<ILicensePoolService>().InviteAsync(pool.ItemId, email, user.Identity?.Name, cancellationToken);

        return await AnswerAsync(services, result, result.Seat?.State == LicenseSeatState.Assigned
            ? $"{email} is already a member and has the seat."
            : $"{email} is invited. The seat is held until they accept.");
    }
}

/// <summary>
/// Takes a seat back, as the Take back button of the seats page does: the holder's seat enrollment ends and the seat is
/// free again.
/// </summary>
internal sealed class TakeBackLearningSeatTool : LearningSeatToolBase
{
    public const string TheName = "takeBackLearningSeat";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Takes back a seat of the user's account: the enrollment the seat gave its holder ends (or the invitation is withdrawn) and the seat is free again.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "seatId": { "type": "string", "description": "The seat's id (listMyLearningSeats returns it)." },
            "poolId": { "type": "string", "description": "Optional. The seat's pool." }
          },
          "required": ["seatId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var portal = services.GetRequiredService<LearningSeatsPortal>();

        if (await portal.FindAdminAccountAsync(user, cancellationToken) is null)
        {
            return NotAnAdmin;
        }

        var seatId = Read(arguments, "seatId");
        var seat = await portal.FindOwnSeatAsync(user, Read(arguments, "poolId"), seatId, cancellationToken);

        if (seat is null)
        {
            return $"Nothing was done: '{seatId}' is not a seat of the user's account.";
        }

        if (seat.State == LicenseSeatState.Removed)
        {
            return "Nothing was done: the seat is already free.";
        }

        var result = await services.GetRequiredService<ILicensePoolService>().RemoveAsync(seat.ItemId, user.Identity?.Name, cancellationToken);

        return await AnswerAsync(services, result, "The seat has been taken back and is free again.");
    }
}
