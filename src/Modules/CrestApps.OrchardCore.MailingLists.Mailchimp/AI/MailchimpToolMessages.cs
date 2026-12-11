using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.AI;

/// <summary>
/// What the Mailchimp list tools say when a list's action can't run.
/// </summary>
internal static class MailchimpToolMessages
{
    /// <summary>
    /// Returns the refusal for an outcome that stops a list's action before Mailchimp is called, or <see langword="null"/>.
    /// </summary>
    /// <param name="result">The action's result.</param>
    /// <param name="listId">The list's id, as the caller gave it.</param>
    /// <returns>The refusal, starting with "Nothing was done", or <see langword="null"/> for any other outcome.</returns>
    public static string ListProblem(MailchimpAdminResult result, string listId)
        => result.Outcome switch
        {
            MailchimpAdminOutcome.NotMailchimpList when result.List is null => $"Nothing was done: no mailing list has the id '{listId}'. Use listMailingLists to find it.",
            MailchimpAdminOutcome.NotMailchimpList => $"Nothing was done: '{result.List.DisplayText ?? result.List.Name}' is not kept in Mailchimp. Save the list with Mailchimp as its provider first.",
            MailchimpAdminOutcome.NoAudience => "Nothing was done: the list has no Mailchimp audience yet. Choose one (listMailchimpAudiences) and save the list first.",
            MailchimpAdminOutcome.NotConfigured => "Nothing was done: Mailchimp is not set up. Choose the secret that holds the API key in the Mailing Lists settings first.",
            MailchimpAdminOutcome.Unreachable => "Nothing was done: Mailchimp could not be reached from this server.",
            _ => null,
        };
}
