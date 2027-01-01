using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stamps the withholding certificates and checks them: a jurisdiction, a name, lines with a name and a label each, days in
/// order, and no two certificates of a jurisdiction on the same day.
/// </summary>
public sealed partial class IncomeTaxCertificateHandler : CatalogEntryHandlerBase<IncomeTaxCertificate>
{
    private readonly IClock _clock;
    private readonly IncomeTaxCertificateStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCertificateHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxCertificateHandler(IClock clock, IncomeTaxCertificateStore store, IStringLocalizer<IncomeTaxCertificateHandler> stringLocalizer)
    {
        _clock = clock;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<IncomeTaxCertificate> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<IncomeTaxCertificate> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<IncomeTaxCertificate> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<IncomeTaxCertificate> context, CancellationToken cancellationToken = default)
    {
        var certificate = context.Model;

        Normalize(certificate);

        if (!Places().IsMatch(certificate.Jurisdiction ?? string.Empty))
        {
            Fail(S["Enter the jurisdiction, such as US-GA, or US-* for every state with no certificate of its own."], nameof(IncomeTaxCertificate.Jurisdiction));
        }

        if (string.IsNullOrEmpty(certificate.Name))
        {
            Fail(S["The name is required."], nameof(IncomeTaxCertificate.Name));
        }

        if (certificate.Fields.Any(field => string.IsNullOrEmpty(field.Name) || string.IsNullOrEmpty(field.Label)))
        {
            Fail(S["Each line needs a stored name and a label."], nameof(IncomeTaxCertificate.Fields));
        }

        if (certificate.Fields.GroupBy(field => field.Name, StringComparer.Ordinal).FirstOrDefault(group => !string.IsNullOrEmpty(group.Key) && group.Count() > 1) is { } twice)
        {
            Fail(S["Two lines have the stored name {0}.", twice.Key], nameof(IncomeTaxCertificate.Fields));
        }

        foreach (var field in certificate.Fields.Where(field => field.Kind == ElectionFieldKind.Choice))
        {
            if (field.Choices.Count == 0 || field.Choices.Any(choice => string.IsNullOrEmpty(choice.Value) || string.IsNullOrEmpty(choice.Label)))
            {
                Fail(S["Enter the choices of {0}, each with a stored value and a label.", field.Label], nameof(IncomeTaxCertificate.Fields));
            }
        }

        if (!IsDayOfEveryYear(certificate.ExemptionEndsMonth, certificate.ExemptionEndsDay))
        {
            Fail(S["Enter a month and a day of the year for the end of a claim to be exempt, or neither."], nameof(IncomeTaxCertificate.ExemptionEndsMonth));
        }

        if (certificate.EffectiveTo < certificate.EffectiveFrom)
        {
            Fail(S["The last day can't be before the first day."], nameof(IncomeTaxCertificate.EffectiveTo));
        }

        if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != certificate.ItemId
            && other.Jurisdiction == certificate.Jurisdiction
            && (other.EffectiveFrom ?? DateOnly.MinValue) <= (certificate.EffectiveTo ?? DateOnly.MaxValue)
            && (certificate.EffectiveFrom ?? DateOnly.MinValue) <= (other.EffectiveTo ?? DateOnly.MaxValue)))
        {
            Fail(S["There is already a certificate of this jurisdiction on some of these days."], nameof(IncomeTaxCertificate.EffectiveFrom));
        }

        void Fail(string message, string member)
            => context.Result.Fail(new ValidationResult(message, [member]));
    }

    // February 29 isn't a day of every year.
    private static bool IsDayOfEveryYear(int? month, int? day)
        => (month is null && day is null)
            || (month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2027, month.Value));

    private static void Normalize(IncomeTaxCertificate certificate)
    {
        certificate.Jurisdiction = certificate.Jurisdiction?.Trim().ToUpperInvariant();
        certificate.Name = certificate.Name?.Trim();
        certificate.Fields ??= [];

        foreach (var field in certificate.Fields)
        {
            field.Name = field.Name?.Trim();
            field.Label = field.Label?.Trim();
            field.Choices = field.Kind == ElectionFieldKind.Choice ? field.Choices ?? [] : [];
        }
    }

    [GeneratedRegex(@"^[A-Z]{2}(-[A-Z0-9]+)*(-\*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Places();
}
