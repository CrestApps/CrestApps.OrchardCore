using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// The withholding certificate of a jurisdiction (Form W-4, a state's own form, a TD1), with the lines a person fills in, in
/// the form's words. The certificates ship as recipes and are edited on the site, like the income tax rules.
/// </summary>
public sealed class IncomeTaxCertificate : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the jurisdictions it is for: an exact jurisdiction such as US-GA, or a prefix ending in a star such as
    /// US-* for those with no certificate of their own.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the name, such as Form G-4 (Georgia).</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the lines, in the order of the form.</summary>
    public List<IncomeTaxCertificateField> Fields { get; set; } = [];

    /// <summary>
    /// Gets or sets the month of the last day, in the year after, on which a claim to be exempt still holds (2 for February
    /// 15, Form W-4), or <see langword="null"/> when a claim holds until it is replaced.
    /// </summary>
    public int? ExemptionEndsMonth { get; set; }

    /// <summary>Gets or sets the day of <see cref="ExemptionEndsMonth"/>, or <see langword="null"/>.</summary>
    public int? ExemptionEndsDay { get; set; }

    /// <summary>Gets or sets the first day the form is used, or <see langword="null"/> when it always has been.</summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>Gets or sets the last day the form is used, or <see langword="null"/>.</summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>Gets or sets when it was added.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the form is used on a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly date)
        => (EffectiveFrom is null || EffectiveFrom <= date) && (EffectiveTo is null || EffectiveTo >= date);

    /// <summary>
    /// Gets the certificate as the field set the pages and the calculation read.
    /// </summary>
    /// <returns>The field set.</returns>
    public ElectionFieldSet ToFieldSet()
    {
        var set = new ElectionFieldSet
        {
            Jurisdiction = Jurisdiction,
            DisplayName = Text(Name),
            ExemptionEnds = ExemptionEndsMonth is { } month && ExemptionEndsDay is { } day ? (month, day) : null,
        };

        foreach (var field in Fields ?? [])
        {
            set.Fields.Add(new ElectionField(field.Name, Text(field.Label), field.Kind)
            {
                ByPayer = field.ByPayer,
                Choices = [.. (field.Choices ?? []).Select(choice => (choice.Value, Text(choice.Label)))],
            });
        }

        return set;
    }

    // A site can translate the words of a form, with this type as their context.
    private static LocalizationSource Text(string value)
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        => LocalizationSource.Create<IncomeTaxCertificate>(value ?? string.Empty);
#pragma warning restore OCLOC103
}
