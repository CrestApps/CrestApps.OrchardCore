using System.Text.Json;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The choices of a submission that wasn't sent, kept until the document's page shows the form again, so a person
/// corrects what is missing without typing the rest once more.
/// </summary>
public sealed class EFilingChoices
{
    private const string Key = "EFiling.Choices";

    /// <summary>Gets or sets the kind of document.</summary>
    public string TargetType { get; set; }

    /// <summary>Gets or sets the document.</summary>
    public string TargetId { get; set; }

    /// <summary>Gets or sets the format chosen.</summary>
    public string Format { get; set; }

    /// <summary>Gets or sets the channel chosen.</summary>
    public string Transport { get; set; }

    /// <summary>Gets or sets a value indicating whether it was a test.</summary>
    public bool IsTest { get; set; }

    /// <summary>Gets or sets the choices for the format and the channel.</summary>
    public Dictionary<string, string> Options { get; set; } = [];

    /// <summary>
    /// Keeps the choices of a request for the next page.
    /// </summary>
    /// <param name="tempData">Where they are kept.</param>
    /// <param name="request">The request.</param>
    public static void Keep(ITempDataDictionary tempData, EFileSubmissionRequest request)
    {
        ArgumentNullException.ThrowIfNull(tempData);
        ArgumentNullException.ThrowIfNull(request);

        tempData[Key] = JsonSerializer.Serialize(new EFilingChoices
        {
            TargetType = request.Target.Type,
            TargetId = request.Target.Id,
            Format = request.Format,
            Transport = request.Transport,
            IsTest = request.IsTest,
            Options = new(request.Options, StringComparer.Ordinal),
        });
    }

    /// <summary>
    /// Fills a request with the choices kept for its document, if there are any.
    /// </summary>
    /// <param name="tempData">Where they are kept.</param>
    /// <param name="request">The request.</param>
    public static void Restore(ITempDataDictionary tempData, EFileSubmissionRequest request)
    {
        ArgumentNullException.ThrowIfNull(tempData);
        ArgumentNullException.ThrowIfNull(request);

        if (tempData[Key] is not string json
            || JsonSerializer.Deserialize<EFilingChoices>(json) is not { } choices
            || choices.TargetType != request.Target.Type
            || choices.TargetId != request.Target.Id)
        {
            return;
        }

        request.Format = choices.Format;
        request.Transport = choices.Transport;
        request.IsTest = choices.IsTest;

        foreach (var (name, value) in choices.Options)
        {
            request.Options[name] = value;
        }
    }
}
