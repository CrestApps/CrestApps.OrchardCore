using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The box a person ticks to accept the terms, on the checkout and on the page that asks again.
/// </summary>
public sealed class SiteTermsForm
{
    private readonly SoldSiteTerms _terms;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteTermsForm"/> class.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteTermsForm(
        SoldSiteTerms terms,
        IStringLocalizer<SiteTermsForm> stringLocalizer)
    {
        _terms = terms;
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills in what the form shows.
    /// </summary>
    /// <param name="model">The model of the form.</param>
    /// <param name="outstanding">The documents to accept.</param>
    public void Populate(SiteTermsViewModel model, IReadOnlyCollection<WaiverStanding> outstanding)
    {
        model.Shown = GetVersions(outstanding);
        model.ConsentText = _terms.ConsentText;
        model.AcceptedBefore = outstanding.Any(standing => standing.State == WaiverStandingState.SignAgain);
        model.Texts = [.. outstanding.Select(standing => new SiteTermsText(standing.Document.Name, standing.Document.GetCurrentVersion()))];
    }

    /// <summary>
    /// Returns what is wrong with a posted form, or <see langword="null"/> when the person accepted the texts as they are now.
    /// </summary>
    /// <param name="model">The posted form.</param>
    /// <param name="outstanding">The documents to accept.</param>
    public string FindError(SiteTermsViewModel model, IReadOnlyCollection<WaiverStanding> outstanding)
    {
        if (!model.Accept)
        {
            return S["Read the texts and accept them to continue."];
        }

        return string.Equals(model.Shown, GetVersions(outstanding), StringComparison.Ordinal)
            ? null
            : S["A text changed while you read it. Read the new version, then accept it."];
    }

    private static string GetVersions(IEnumerable<WaiverStanding> outstanding)
        => string.Join(',', outstanding.Select(standing => $"{standing.Document.ItemId}:{standing.Document.GetCurrentVersion().Number}"));
}
