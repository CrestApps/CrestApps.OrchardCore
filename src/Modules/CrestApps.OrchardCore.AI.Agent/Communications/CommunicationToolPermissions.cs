using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// The permissions of the AI tools that send a message. Without them, <c>sendEmail</c> and <c>sendSmsMessage</c> send
/// only to the customer of the conversation they run in, and <c>sendNotification</c> does not run.
/// </summary>
internal static class CommunicationToolPermissions
{
    /// <summary>
    /// Lets the caller of <c>sendEmail</c> send to any address.
    /// </summary>
    public static readonly Permission SendEmail = new("SendEmailWithAITools", LocalizationSource.Create("Send e-mail to any address with AI tools", typeof(CommunicationToolPermissions)));

    /// <summary>
    /// Lets the caller of <c>sendSmsMessage</c> text any phone number.
    /// </summary>
    public static readonly Permission SendSms = new("SendSmsWithAITools", LocalizationSource.Create("Send SMS to any phone number with AI tools", typeof(CommunicationToolPermissions)));

    /// <summary>
    /// Lets the caller of <c>sendNotification</c> notify the users of the site.
    /// </summary>
    public static readonly Permission SendNotifications = new("SendNotificationsWithAITools", LocalizationSource.Create("Send notifications to users with AI tools", typeof(CommunicationToolPermissions)));
}

/// <summary>
/// Adds the permission of one AI tool that sends a message, and gives it to administrators.
/// </summary>
internal abstract class CommunicationToolPermissionProvider : IPermissionProvider
{
    private readonly Permission[] _permissions;

    protected CommunicationToolPermissionProvider(Permission permission)
    {
        _permissions = [permission];
    }

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>(_permissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = OrchardCoreConstants.Roles.Administrator,
            Permissions = _permissions,
        },
    ];
}

/// <summary>
/// Adds <see cref="CommunicationToolPermissions.SendEmail"/>.
/// </summary>
internal sealed class SendEmailToolPermissionProvider : CommunicationToolPermissionProvider
{
    public SendEmailToolPermissionProvider()
        : base(CommunicationToolPermissions.SendEmail)
    {
    }
}

/// <summary>
/// Adds <see cref="CommunicationToolPermissions.SendSms"/>.
/// </summary>
internal sealed class SendSmsToolPermissionProvider : CommunicationToolPermissionProvider
{
    public SendSmsToolPermissionProvider()
        : base(CommunicationToolPermissions.SendSms)
    {
    }
}

/// <summary>
/// Adds <see cref="CommunicationToolPermissions.SendNotifications"/>.
/// </summary>
internal sealed class SendNotificationToolPermissionProvider : CommunicationToolPermissionProvider
{
    public SendNotificationToolPermissionProvider()
        : base(CommunicationToolPermissions.SendNotifications)
    {
    }
}
