using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.Services;
using CrestApps.OrchardCore.Learning.Credentials.ViewModels;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Credentials.Drivers;

/// <summary>
/// The editor of a credential definition: the achievement it states and the rules that award it.
/// </summary>
internal sealed class CredentialDefinitionPartDisplayDriver : ContentPartDisplayDriver<CredentialDefinitionPart>
{
    private readonly IEnumerable<ICredentialRuleKind> _ruleKinds;
    private readonly CredentialDefinitionEditor _editor;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialDefinitionPartDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleKinds">The registered rule kinds.</param>
    /// <param name="services">The services, for the Skills managers when Skills is on.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public CredentialDefinitionPartDisplayDriver(
        IEnumerable<ICredentialRuleKind> ruleKinds,
        IServiceProvider services,
        CredentialDefinitionEditor editor,
        IStringLocalizer<CredentialDefinitionPartDisplayDriver> stringLocalizer)
    {
        _ruleKinds = ruleKinds;
        _editor = editor;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(CredentialDefinitionPart part, BuildPartEditorContext context)
        => Initialize<CredentialDefinitionPartViewModel>(GetEditorShapeType(context), async model =>
        {
            var values = CredentialDefinitionEditor.ToModel(part);

            model.Description = values.Description;
            model.Criteria = values.Criteria;
            model.AchievementType = values.AchievementType;
            model.Tags = values.Tags;
            model.ValidityMonths = values.ValidityMonths;
            model.SkillId = values.SkillId;
            model.CertificationId = values.CertificationId;
            model.Rules = values.Rules;
            model.Alignments = values.Alignments;
            await PopulateAsync(model);
        });

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(CredentialDefinitionPart part, UpdatePartEditorContext context)
    {
        var model = new CredentialDefinitionPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var (field, message) in _editor.Apply(part, model))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return Edit(part, context);
    }

    private async Task PopulateAsync(CredentialDefinitionPartViewModel model)
    {
        model.AchievementTypes = CredentialsConstants.AchievementTypes
            .Select(type => new SelectListItem(AchievementTypeName(type), type))
            .ToList();

        foreach (var kind in _ruleKinds)
        {
            var group = new SelectListGroup { Name = kind.DisplayName.Value };

            foreach (var target in await kind.ListTargetsAsync())
            {
                model.RuleOptions.Add(new SelectListItem(target.Title, $"{kind.Kind}|{target.Id}") { Group = group });
            }
        }

        var skills = _services.GetService<ISkillManager>();
        var certifications = _services.GetService<ICertificationManager>();

        model.SkillsEnabled = skills is not null;

        if (skills is not null)
        {
            model.Skills = (await skills.GetEnabledAsync()).Select(skill => new SelectListItem(skill.Name, skill.ItemId)).ToList();
        }

        if (certifications is not null)
        {
            model.Certifications = (await certifications.GetEnabledAsync()).Select(certification => new SelectListItem(certification.Name, certification.ItemId)).ToList();
        }
    }

    private string AchievementTypeName(string type)
        => type switch
        {
            "Badge" => S["Badge"],
            "Certificate" => S["Certificate"],
            "CertificateOfCompletion" => S["Certificate of completion"],
            "Certification" => S["Certification"],
            "Course" => S["Course"],
            "Competency" => S["Competency"],
            "LearningProgram" => S["Learning program"],
            "MicroCredential" => S["Micro-credential"],
            "Award" => S["Award"],
            "Achievement" => S["Achievement"],
            "License" => S["License"],
            "Membership" => S["Membership"],
            _ => type,
        };
}
