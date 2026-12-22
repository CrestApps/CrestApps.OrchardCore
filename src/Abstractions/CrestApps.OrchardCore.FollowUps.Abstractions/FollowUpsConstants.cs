namespace CrestApps.OrchardCore.FollowUps;

/// <summary>
/// The names the Follow-ups module stores and registers.
/// </summary>
public static class FollowUpsConstants
{
    /// <summary>
    /// The YesSql collection of follow-ups.
    /// </summary>
    public const string CollectionName = "FollowUps";

    /// <summary>
    /// The longest record a follow-up can be about, written as <c>Kind:Id</c>.
    /// </summary>
    public const int MaxSubjectLength = 255;

    /// <summary>
    /// The longest kind of record a follow-up can be about.
    /// </summary>
    public const int MaxSubjectKindLength = 100;

    /// <summary>
    /// The longest recipient a follow-up can have, written as <c>Kind:Id</c>.
    /// </summary>
    public const int MaxRecipientLength = 255;

    /// <summary>
    /// The group of the follow-up settings on the site settings page.
    /// </summary>
    public const string SettingsGroupId = "followUps";

    /// <summary>
    /// The prefix of the notification type of each follow-up kind; never change it.
    /// </summary>
    public const string NotificationTypePrefix = "FollowUp.";

    /// <summary>
    /// The prefix of the e-mail kind of each follow-up kind; never change it.
    /// </summary>
    public const string EmailKindPrefix = "follow-up-";

    /// <summary>
    /// Gets the notification type a follow-up kind's notices are sent as, which each person chooses delivery for.
    /// </summary>
    /// <param name="kind">The follow-up kind's name.</param>
    /// <returns>The notification type.</returns>
    public static string NotificationType(string kind)
        => NotificationTypePrefix + kind;

    /// <summary>
    /// Gets the e-mail kind a follow-up kind's e-mails are sent as, which names the site's template of them.
    /// </summary>
    /// <param name="kind">The follow-up kind's name.</param>
    /// <returns>The e-mail kind.</returns>
    public static string EmailKind(string kind)
        => EmailKindPrefix + kind;

    /// <summary>
    /// The feature ids of the module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Follow-ups feature.
        /// </summary>
        public const string FollowUps = "CrestApps.OrchardCore.FollowUps";
    }
}
