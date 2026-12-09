using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Accounts.AI;

/// <summary>
/// Lists the members of the signed-in person's own account, as the Account members page of their storefront account
/// shows them (<see cref="AccountMemberPages"/>): every member sees the members and who manages the account, and an
/// account admin also sees the invitations still waiting. It takes no account: it works on the account the caller is a
/// member of.
/// </summary>
internal sealed class ListMyAccountMembersTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyAccountMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the members of the signed-in person's own account (the business or household they buy for) with their role, and, for an account admin, the invitations still waiting. It takes no account and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var page = await services.GetRequiredService<AccountMemberPages>().BuildAsync(caller, cancellationToken);

        if (page is null)
        {
            return MyAccountMemberToolResults.NotAMember;
        }

        var invitations = new List<object>();

        foreach (var invitation in page.Invitations)
        {
            invitations.Add(new
            {
                invitationId = invitation.ItemId,
                email = invitation.Email,
                role = invitation.Role.ToString(),
                invitedBy = invitation.InvitedBy,
                invitedAt = await LocalTimeAsync(services, invitation.InvitedUtc),
                expiresAt = await LocalTimeAsync(services, invitation.ExpiresUtc),
            });
        }

        return Json(new
        {
            account = page.AccountName,
            youAreAdmin = page.IsAdmin,
            members = page.Members.Select(member => new
            {
                userName = member.UserName,
                email = member.Email,
                role = member.Role.ToString(),
            }).ToList(),
            invitations = page.IsAdmin ? invitations : null,
            note = page.IsAdmin
                ? "Invite a person with inviteMyAccountMember; take a waiting invitation back with revokeMyAccountInvitation and its invitationId."
                : "Only an admin of the account sees its invitations and invites people.",
        });
    }
}

/// <summary>
/// Invites a person by e-mail to the signed-in account admin's own account, as the Invite a Person form of the Account
/// members page does (<see cref="AccountMemberPages"/>): the invitation service e-mails the person a link that works
/// for 14 days, and an earlier waiting invitation to the same address is taken back. The link's token is never returned.
/// </summary>
internal sealed class InviteMyAccountMemberTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "inviteMyAccountMember";

    /// <summary>
    /// The longest message the form takes.
    /// </summary>
    public const int MaxMessageLength = 500;

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        "email": {
          "type": "string",
          "description": "The e-mail address of the person to invite."
        },
        "role": {
          "type": "string",
          "enum": ["Member", "Admin"],
          "description": "Member (acts for the account in what they do themselves) or Admin (also manages the account for the others). Member when left out."
        },
        "message": {
          "type": "string",
          "description": "A short message for the invitation e-mail, at most {{MaxMessageLength}} characters."
        }
      },
      "required": ["email"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For an admin of the signed-in person's own account: e-mails an invitation to join the account as a Member or Admin. The link works for 14 days and goes only to the person invited.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var role = AccountMemberRole.Member;

        if ((Has(arguments, "role") && !Enum.TryParse(ReadString(arguments, "role"), ignoreCase: true, out role)) || !Enum.IsDefined(role))
        {
            return "Nothing was sent: role must be Member or Admin.";
        }

        var message = ReadString(arguments, "message");

        if (message?.Length > MaxMessageLength)
        {
            return $"Nothing was sent: the message is at most {MaxMessageLength} characters.";
        }

        var result = await services.GetRequiredService<AccountMemberPages>().InviteAsync(caller, ReadString(arguments, "email"), role, message, cancellationToken);

        if (result is null)
        {
            return MyAccountMemberToolResults.NotAnAdmin;
        }

        if (!result.Succeeded)
        {
            return $"Nothing was sent: {result.Error}";
        }

        return Json(new
        {
            invitationId = result.Invitation.ItemId,
            email = result.Invitation.Email,
            role = result.Invitation.Role.ToString(),
            expiresAt = await LocalTimeAsync(services, result.Invitation.ExpiresUtc),
            message = $"{result.Invitation.Email} is invited. The invitation e-mail has the link, which works for 14 days.",
        });
    }
}

/// <summary>
/// Takes back a waiting invitation to the signed-in account admin's own account, as the Take Back button of the Account
/// members page does (<see cref="AccountMemberPages"/>). An invitation of another account answers as one that does not
/// exist.
/// </summary>
internal sealed class RevokeMyAccountInvitationTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "revokeMyAccountInvitation";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "invitationId": {
          "type": "string",
          "description": "The id of the waiting invitation, from listMyAccountMembers."
        }
      },
      "required": ["invitationId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For an admin of the signed-in person's own account: takes back a waiting invitation to join the account, so its link stops working.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var invitationId = ReadString(arguments, "invitationId");
        var (result, invitation) = await services.GetRequiredService<AccountMemberPages>().RevokeAsync(caller, invitationId, cancellationToken);

        return result switch
        {
            AccountInvitationRevokeResult.Revoked => Json(new
            {
                invitationId = invitation.ItemId,
                email = invitation.Email,
                revoked = true,
                message = $"The invitation to {invitation.Email} has been taken back.",
            }),
            AccountInvitationRevokeResult.AlreadyClosed => $"Nothing was changed: the invitation to {invitation.Email} was already accepted, taken back or expired.",
            AccountInvitationRevokeResult.NotFound => $"Nothing was changed: your account has no invitation with the id '{invitationId}'. Use listMyAccountMembers for the waiting ones.",
            _ => MyAccountMemberToolResults.NotAnAdmin,
        };
    }
}

/// <summary>
/// The answers the account member self-service tools share.
/// </summary>
internal static class MyAccountMemberToolResults
{
    /// <summary>
    /// The answer to a caller who is a member of no account.
    /// </summary>
    public const string NotAMember = "Nothing was found: you are not a member of an account. An account admin invites you by e-mail.";

    /// <summary>
    /// The answer to a caller who does not manage their account.
    /// </summary>
    public const string NotAnAdmin = "Nothing was done: only an admin of your account invites people and takes invitations back. Ask an admin of your account; listMyAccountMembers shows who they are.";
}
