using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// What the caller said an invitation is for, kept in the invitation's properties and given to the response that is
/// started with its link.
/// </summary>
public sealed class SurveyInvitationDetails
{
    /// <summary>
    /// Gets or sets what the invitation is for: a recipient gets one invitation of a list for each reference.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets what the person is asked about, as the message names it.
    /// </summary>
    public string About { get; set; }

    /// <summary>
    /// Gets or sets the values of the survey's hidden variables.
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];

    /// <summary>
    /// Gets or sets the properties the response gets.
    /// </summary>
    public Dictionary<string, string> Properties { get; set; } = [];

    /// <summary>
    /// Gets the details of an invitation.
    /// </summary>
    /// <param name="invitation">The invitation.</param>
    /// <returns>The details, empty when the caller gave none.</returns>
    public static SurveyInvitationDetails Of(SurveyInvitation invitation)
        => invitation is not null && invitation.TryGet<SurveyInvitationDetails>(out var details) && details is not null ? details : new SurveyInvitationDetails();

    /// <summary>
    /// Keeps the details a caller gave. Nothing is stored when it gave none.
    /// </summary>
    /// <param name="invitation">The invitation.</param>
    /// <param name="request">The request.</param>
    public static void Set(SurveyInvitation invitation, SurveyInvitationRequest request)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(request);

        var details = new SurveyInvitationDetails
        {
            Reference = string.IsNullOrEmpty(request.Reference) ? null : request.Reference,
            About = string.IsNullOrWhiteSpace(request.About) ? null : request.About.Trim(),
            Variables = new Dictionary<string, string>(request.Variables ?? [], StringComparer.Ordinal),
            Properties = new Dictionary<string, string>(request.Properties ?? [], StringComparer.Ordinal),
        };

        if (details.Reference is not null || details.About is not null || details.Variables.Count > 0 || details.Properties.Count > 0)
        {
            invitation.Put(details);
        }
    }

    /// <summary>
    /// Gets the properties as a new response takes them.
    /// </summary>
    /// <returns>The properties, or <see langword="null"/> when there are none.</returns>
    public JsonObject ToResponseProperties()
    {
        if (Properties is not { Count: > 0 })
        {
            return null;
        }

        var properties = new JsonObject();

        foreach (var (name, value) in Properties)
        {
            properties[name] = value;
        }

        return properties;
    }
}
