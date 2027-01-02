using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Outreach.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Writes an invitation: the words of the person who sends it, and below them how this reader signs in.
/// </summary>
public sealed class MoodleInvitationWriter
{
    private readonly HtmlEncoder _encoder;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationWriter"/> class.
    /// </summary>
    /// <param name="encoder">The HTML encoder.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleInvitationWriter(HtmlEncoder encoder, IStringLocalizer<MoodleInvitationWriter> stringLocalizer)
    {
        _encoder = encoder;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes an invitation in the current culture.
    /// </summary>
    /// <param name="template">The subject and the message, as plain text.</param>
    /// <param name="reader">The person who reads it.</param>
    /// <param name="links">The pages it can send them to.</param>
    /// <returns>The email.</returns>
    public OutreachContent Write(OutreachTemplate template, MoodleInvitationReader reader, MoodleInvitationLinks links)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(links);

        var (how, button, url) = Explain(reader.Password, links);
        var paragraphs = new List<string> { S["Hello {0},", reader.Name].Value };

        paragraphs.AddRange((template.Body ?? string.Empty).ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        paragraphs.Add(S["Your user name: {0}", reader.UserName].Value);
        paragraphs.Add(how);

        var last = reader.Password != MoodleInvitationPassword.None && links.ChoosePassword is not null
            ? S["You don't remember your password? Choose a new one: {0}", links.ChoosePassword].Value
            : null;
        var html = new StringBuilder("<div dir=\"").Append(CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? "rtl" : "ltr").Append("\" style=\"font-family:Arial,sans-serif;font-size:16px;line-height:1.5\">");

        foreach (var paragraph in paragraphs)
        {
            html.Append("<p>").AppendJoin("<br>", paragraph.Split('\n').Select(_encoder.Encode)).Append("</p>");
        }

        html.Append("<p><a href=\"").Append(_encoder.Encode(url))
            .Append("\" style=\"display:inline-block;padding:10px 18px;background:#0d6efd;color:#ffffff;text-decoration:none;border-radius:4px\">")
            .Append(_encoder.Encode(button)).Append("</a></p>");

        if (last is not null)
        {
            html.Append("<p>").Append(_encoder.Encode(last)).Append("</p>");
        }

        return new OutreachContent
        {
            Subject = template.Subject,
            Body = html.Append("</div>").ToString(),
            IsHtml = true,
            TextBody = string.Join("\n\n", [.. paragraphs, button + ": " + url, .. last is null ? Array.Empty<string>() : [last]]),
        };
    }

    private (string How, string Button, string Url) Explain(MoodleInvitationPassword password, MoodleInvitationLinks links)
        => (password, links) switch
        {
            (MoodleInvitationPassword.Moodle, _) => (S["Sign in with the password you had in Moodle."].Value, S["Sign in"].Value, links.SignIn),
            (MoodleInvitationPassword.Own, _) => (S["Sign in with your password."].Value, S["Sign in"].Value, links.SignIn),
            (_, { ChoosePassword: { } choose }) => (S["You have no password here yet. Choose one: enter your user name or this email address, and we send you a link."].Value, S["Choose a password"].Value, choose),
            (_, { EmailCode: { } code }) => (S["You need no password. Enter this email address, and we send you a code to sign in with."].Value, S["Sign in with a code"].Value, code),
            _ => (S["Sign in the way your organization does."].Value, S["Sign in"].Value, links.SignIn),
        };
}
