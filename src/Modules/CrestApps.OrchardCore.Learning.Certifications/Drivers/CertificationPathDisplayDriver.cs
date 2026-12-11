using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Certifications.ViewModels;
using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Certifications.Drivers;

/// <summary>
/// The "Earned Through Learning", "Requirements" and "Expiry and Renewal" cards of the certification editor: the
/// requirements, the reference date, the renewal window and grace period. The path is saved with the certification, never without it.
/// </summary>
internal sealed class CertificationPathDisplayDriver : DisplayDriver<Certification>
{
    private const int EmptyRows = 2;

    private readonly ICertificationPathService _paths;
    private readonly IEnumerable<ICertificationRequirement> _requirements;
    private readonly PendingCertificationPath _pending;
    private readonly CertificationPathEditor _editor;

    internal readonly IStringLocalizer S;

    public CertificationPathDisplayDriver(
        ICertificationPathService paths,
        IEnumerable<ICertificationRequirement> requirements,
        PendingCertificationPath pending,
        CertificationPathEditor editor,
        IStringLocalizer<CertificationPathDisplayDriver> stringLocalizer)
    {
        _editor = editor;
        _paths = paths;
        _requirements = requirements;
        _pending = pending;
        S = stringLocalizer;
    }

    // Every driver of a model gets the model's name as its prefix; this card has its own, so its "Enabled" does not
    // collide with the certification's.
    protected override void BuildPrefix(Certification model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? "CertificationPath" : $"{htmlFieldPrefix}.CertificationPath";

    public override IDisplayResult Edit(Certification certification, BuildEditorContext context)
    {
        // The three cards share one read of the path and its options.
        var source = new Lazy<Task<CertificationPathViewModel>>(() => BuildAsync(certification, context.IsNew));

        return Combine(
            Initialize<CertificationPathViewModel>("CertificationPath_Edit", async model => Populate(await source.Value, model))
                .Location(l => l.Zone("Content", "10").Card(S["Earned Through Learning"], "10")),
            Initialize<CertificationPathViewModel>("CertificationPathRequirements_Edit", async model => Populate(await source.Value, model))
                .Location(l => l.Zone("Content", "11").Card(S["Requirements"], "11")),
            Initialize<CertificationPathViewModel>("CertificationPathRenewal_Edit", async model => Populate(await source.Value, model))
                .Location(l => l.Zone("Content", "12").Card(S["Expiry and Renewal"], "12")));
    }

    private async Task<CertificationPathViewModel> BuildAsync(Certification certification, bool isNew)
    {
        var path = _pending.Path ?? (isNew ? null : await _paths.FindByCertificationAsync(certification.ItemId));
        var model = CertificationPathEditor.ToModel(path);

        model.InitialRequirements.AddRange(Enumerable.Range(0, EmptyRows).Select(_ => new CertificationRequirementRow()));
        model.RenewalRequirements.AddRange(Enumerable.Range(0, EmptyRows).Select(_ => new CertificationRequirementRow()));
        model.KindOptions = _requirements.Select(kind => new SelectListItem(kind.DisplayName, kind.Kind)).ToList();
        model.TargetOptions = await TargetOptionsAsync();

        return model;
    }

    private static void Populate(CertificationPathViewModel source, CertificationPathViewModel model)
    {
        model.Earned = source.Earned;
        model.PathId = source.PathId;
        model.Enabled = source.Enabled;
        model.Join = source.Join;
        model.InitialRequirements = source.InitialRequirements;
        model.RenewalRequirements = source.RenewalRequirements;
        model.ReferenceDate = source.ReferenceDate;
        model.FixedMonth = source.FixedMonth;
        model.FixedDay = source.FixedDay;
        model.MinimumIntervalMonths = source.MinimumIntervalMonths;
        model.RenewalWindowDays = source.RenewalWindowDays;
        model.GracePeriodDays = source.GracePeriodDays;
        model.StartsOnFirstRequirement = source.StartsOnFirstRequirement;
        model.EnrollOnRenewal = source.EnrollOnRenewal;
        model.KindOptions = source.KindOptions;
        model.TargetOptions = source.TargetOptions;
    }

    public override async Task<IDisplayResult> UpdateAsync(Certification certification, UpdateEditorContext context)
    {
        var model = new CertificationPathViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var edit = await _editor.ApplyAsync(certification, context.IsNew, model);

        foreach (var (field, message) in edit.Errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        if (edit.Path is not null)
        {
            _pending.Path = edit.Path;
        }

        return Edit(certification, context);
    }

    private async Task<List<SelectListItem>> TargetOptionsAsync()
    {
        var groups = new Dictionary<CertificationPathTargetKind, SelectListGroup>
        {
            [CertificationPathTargetKind.Course] = new() { Name = S["Courses"] },
            [CertificationPathTargetKind.Quiz] = new() { Name = S["Quizzes"] },
            [CertificationPathTargetKind.CreditType] = new() { Name = S["Education credits"] },
        };

        return (await _editor.ListTargetsAsync())
            .Select(target => new SelectListItem(target.Title, target.Id) { Group = groups[target.Kind] })
            .ToList();
    }
}
