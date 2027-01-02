using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// Says to whom an e-mail, a text message or a notification goes, before a person approves it.
/// </summary>
internal sealed class CommunicationCallDescriber : IAIToolCallDescriber
{
    private readonly UserManager<IUser> _userManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CommunicationCallDescriber"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CommunicationCallDescriber(
        UserManager<IUser> userManager,
        IStringLocalizer<CommunicationCallDescriber> stringLocalizer)
    {
        _userManager = userManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        => toolName switch
        {
            SendEmailTool.TheName => await DescribeEmailAsync(arguments),
            SendSmsTool.TheName => await DescribeTextAsync(arguments),
            _ => await DescribeNotificationAsync(arguments),
        };

    private async Task<string> DescribeEmailAsync(AIFunctionArguments arguments)
    {
        // The same rule as the tool: a visitor's conversation can only write to its own visitor, whatever the call says.
        var allowed = await SendEmailRecipientRule.Instance.DecideAsync(arguments.Services, arguments);

        if (!allowed.IsAllowed)
        {
            return S["This will be refused: this conversation may not e-mail that address."];
        }

        var to = allowed.OnlyTo ?? AIModuleTools.ReadString(arguments, "to");
        var subject = AIModuleTools.ReadString(arguments, "subject");

        if (to is null || subject is null)
        {
            return null;
        }

        string[] copies = allowed.OnlyTo is null
            ? [.. new[] { AIModuleTools.ReadString(arguments, "cc"), AIModuleTools.ReadString(arguments, "bcc") }.Where(address => address is not null)]
            : [];

        return copies.Length == 0
            ? S["E-mail {0} with the subject '{1}'. It can't be taken back.", to, subject]
            : S["E-mail {0}, with a copy to {1}, with the subject '{2}'. It can't be taken back.", to, string.Join(", ", copies), subject];
    }

    private async Task<string> DescribeTextAsync(AIFunctionArguments arguments)
    {
        var allowed = await SendSmsRecipientRule.Instance.DecideAsync(arguments.Services, arguments);

        if (!allowed.IsAllowed)
        {
            return S["This will be refused: this conversation may not text that number."];
        }

        var phone = allowed.OnlyTo ?? AIModuleTools.ReadString(arguments, "phone");

        // Without a number the tool texts the customer of the conversation.
        return phone is null
            ? S["Text the customer of this conversation. It can't be taken back."]
            : S["Text {0}. It can't be taken back.", phone];
    }

    private async Task<string> DescribeNotificationAsync(AIFunctionArguments arguments)
    {
        var userId = AIModuleTools.ReadString(arguments, "userId");

        if (userId is null || AIModuleTools.ReadString(arguments, "subject") is not { } subject)
        {
            return null;
        }

        return await _userManager.FindByIdAsync(userId) is { } user
            ? S["Notify the user '{0}' with the subject '{1}'.", user.UserName, subject]
            : S["This will be refused: no user has the id '{0}'.", userId];
    }
}
