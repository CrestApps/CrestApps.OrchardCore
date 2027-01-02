using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Reads from a sentence what an e-mail address in it is for. "Contact form messages go to admin@example.com" tells the site
/// what to do, and "a page with a form and our e-mail hello@example.com" is for visitors. Only words that lead to the address
/// itself count: a form that is merely named near it says nothing.
/// </summary>
internal static partial class WrittenEmailPurposes
{
    // How much of a long sentence around the address is read.
    private const int MaxLength = 250;

    private const string Things = @"\b(?:forms?|messages?|submissions?|notifications?|enquir(?:y|ies)|inquir(?:y|ies)|requests?|bookings?|reservations?|kontaktformular\p{L}*|formulare?|nachrichten|anfragen|formulaires?|formularios?|mensajes|solicitudes)\b";

    private const string Goes = @"\b(?:go|goes|going|come|comes|send|sends|sent|sending|forward(?:s|ed)?|deliver(?:s|ed)?|e-?mail(?:s|ed)?|mail(?:s|ed)?|arrives?|lands?|routed?|directed?|submit(?:s|ted)?|gehen|geht|gesendet|geschickt|senden|schicken|vont|va|envoyée?s?|envoyer|van|enviar|enviados?)\b";

    // To hello@example.com, and to my inbox at hello@example.com.
    private const string To = @"(?:\bto[\s:]+(?:(?!(?:and|or|with|is|page)\b)[\p{L}'’-]+[\s:]+){0,4}|\b(?:an|à|a)\s+)[""'“„«<(]*$";

    /// <summary>
    /// Reads what an address is for.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="index">Where the address starts.</param>
    /// <param name="length">The length of the address.</param>
    public static WrittenEmailPurpose Read(string sentence, int index, int length)
    {
        var before = sentence[Math.Max(0, index - MaxLength)..index];
        var after = sentence[(index + length)..Math.Min(sentence.Length, index + length + MaxLength)];

        try
        {
            if (HiddenBeforePattern().IsMatch(before) || HiddenAfterPattern().IsMatch(after))
            {
                return WrittenEmailPurpose.Messages;
            }

            // What comes before the last "and" or comma can be about something else, such as what visitors can do.
            var clause = before[(ClausePattern().Match(before) is { Success: true } end ? end.Index + end.Length : 0)..];
            var goesHere = GoesToPattern().IsMatch(clause);
            var isForVisitors = ForVisitorsPattern().IsMatch(clause) || (!goesHere && ForVisitorsPattern().IsMatch(before)) || ShownPattern().IsMatch(after);

            if (isForVisitors)
            {
                return WrittenEmailPurpose.Visitors;
            }

            if (goesHere ||
                GoesToPattern().IsMatch(before) ||
                SendToPattern().IsMatch(before) ||
                ReachPattern().IsMatch(before) ||
                ReceivePattern().IsMatch(before) ||
                RecipientPattern().IsMatch(before) ||
                GetsPattern().IsMatch(after) ||
                (NotifyPattern().IsMatch(before) && ThingsPattern().IsMatch(after)))
            {
                return WrittenEmailPurpose.Messages;
            }

            return ThingsPattern().IsMatch(before) || ThingsPattern().IsMatch(after) ? WrittenEmailPurpose.Unclear : WrittenEmailPurpose.Visitors;
        }
        catch (RegexMatchTimeoutException)
        {
            return WrittenEmailPurpose.Unclear;
        }
    }

    [GeneratedRegex(@"(?:[,;]|\band\b)(?!.*(?:[,;]|\band\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, 1000)]
    private static partial Regex ClausePattern();

    [GeneratedRegex(Things, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ThingsPattern();

    // Contact form messages go to, messages are sent straight to, and messages to.
    [GeneratedRegex(Things + @"[^@]{0,80}?" + Goes + @"(?:\s+(?!(?:and|or)\b)[\p{L}'’-]+){0,4}?\s+" + To + @"|\b(?:messages|submissions|notifications)\s+" + To, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex GoesToPattern();

    // Send the messages of the form to.
    [GeneratedRegex(@"\b(?:send|forward|deliver|route|direct|e-?mail|mail)\b(?:\s+(?!(?:and|or)\b)[\p{L}'’-]+){0,5}?\s+" + Things + @"[^@]{0,40}?" + To, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SendToPattern();

    // I want to receive the messages at, and the contact form e-mails.
    [GeneratedRegex(@"\b(?:receive|(?:I|we|to)\s+get)\b[^@]{0,40}?" + Things + @"(?:\s+(?!(?:and|or)\b)[\p{L}'’-]+){0,3}?\s+(?:at|on|in|via)\s+$|\bforms?\s+(?:(?:should|must|will)\s+)?(?:e-?mails?|notify|notifies)\s+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ReceivePattern();

    // Messages should reach me at, and the form should e-mail me at.
    [GeneratedRegex(Things + @"[^@]{0,80}?(?:\b(?:should|shall|must|will|to)\s+|" + Things + @"\s+)(?:reach(?:es)?|e-?mails?|notify|notifies)\s+[\p{L}'’-]+(?:\s+[\p{L}'’-]+)?\s+(?:at|on|by|via|under)[\s:]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ReachPattern();

    [GeneratedRegex(@"\brecipients?\b(?:\s+[\p{L}'’-]+){0,5}?[\s:]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex RecipientPattern();

    [GeneratedRegex(@"\b(?:notify|alert)\s+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NotifyPattern();

    // admin@example.com should get the messages.
    [GeneratedRegex(@"^[""'”“»>)]*\s+(?:(?:should|shall|must|will|needs\s+to|has\s+to)\s+)?(?:gets?|receives?)\b[^@]{0,60}?" + Things, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex GetsPattern();

    [GeneratedRegex(@"\b(?:don['’]?t|do\s+not|never)\s+(?:\p{L}+\s+)?(?:show|publish|display|print|list|put|mention)\b[^@]{0,40}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HiddenBeforePattern();

    [GeneratedRegex(@"^[^@]{0,60}?\b(?:(?:don['’]?t|do\s+not|never)\s+(?:\p{L}+\s+)?(?:show|publish|display|print|list|put|mention)\s+(?:it|this|that)\b|(?:is|stays?|keep\s+(?:it|this|that))\s+private\b|not\s+(?:be\s+)?(?:shown|public|visible|published|for\s+visitors)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HiddenAfterPattern();

    // Visitors can send a message to, send us a message at, and how to reach us at. "The messages should reach us at" is not one.
    [GeneratedRegex(@"(?<!\b(?:that|which)\s+)\b(?:visitors|customers|clients|guests|people|everyone|anyone)\s+(?:can|may|could|should|will|to|send|write|e-?mail)\b|(?<!\b(?:should|shall|must|will)\s+)\b(?:reach|contact|write(?:\s+to)?|e-?mail|mail|message)\s+us\b|\b(?:send|write)\s+(?:us|your)\b|\bor\s+(?:e-?mail|write|contact|send)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ForVisitorsPattern();

    // Which is shown in the footer too. A form that is shown there is something else.
    [GeneratedRegex(@"^(?:(?!" + Things + @")[^@]){0,60}?\b(?:shown|displayed|visible|publicly|(?:show|display|use)\s+(?:it|this|that))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ShownPattern();
}
