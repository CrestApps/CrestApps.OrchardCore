using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Credentials.Services;

/// <summary>
/// The rules of a credential definition's editor: description and criteria required, an achievement type from the Open
/// Badges list, a validity in months, at most twenty tags, award rules the site offers, and alignments with a name and
/// an http or https address. The part's display driver and the <c>saveCredentialDefinition</c> AI tool both apply the
/// editor's values through it.
/// </summary>
public sealed class CredentialDefinitionEditor
{
    /// <summary>
    /// The most tags a credential has.
    /// </summary>
    public const int MaximumTags = 20;

    /// <summary>
    /// The longest validity, in months.
    /// </summary>
    public const int MaximumValidityMonths = 1200;

    private readonly IEnumerable<ICredentialRuleKind> _ruleKinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialDefinitionEditor"/> class.
    /// </summary>
    public CredentialDefinitionEditor(IEnumerable<ICredentialRuleKind> ruleKinds, IStringLocalizer<CredentialDefinitionEditor> stringLocalizer)
    {
        _ruleKinds = ruleKinds;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the rule kinds the site offers.
    /// </summary>
    public IEnumerable<ICredentialRuleKind> RuleKinds => _ruleKinds;

    /// <summary>
    /// Checks the editor's values and, field by field, applies them to the part. The part is changed even when a value
    /// is refused, as a form post binds it; the caller saves it only without problems.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="model">The editor's values.</param>
    /// <returns>The problems, by field; empty when the values are valid.</returns>
    public IReadOnlyList<(string Field, LocalizedString Message)> Apply(CredentialDefinitionPart part, CredentialDefinitionPartViewModel model)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string Field, LocalizedString Message)>();

        if (string.IsNullOrWhiteSpace(model.Description))
        {
            errors.Add((nameof(model.Description), S["The description is required: the credential states it."]));
        }

        if (string.IsNullOrWhiteSpace(model.Criteria))
        {
            errors.Add((nameof(model.Criteria), S["The criteria are required: say what a person did to earn the credential."]));
        }

        var achievementType = string.IsNullOrWhiteSpace(model.AchievementType) ? "Badge" : model.AchievementType.Trim();

        if (!CredentialsConstants.AchievementTypes.Contains(achievementType, StringComparer.Ordinal))
        {
            errors.Add((nameof(model.AchievementType), S["Pick an achievement type from the list."]));
        }

        if (model.ValidityMonths is { } months && (months < 1 || months > MaximumValidityMonths))
        {
            errors.Add((nameof(model.ValidityMonths), S["The validity is a number of months from 1 to {0}, or empty when the credential does not expire.", MaximumValidityMonths]));
        }

        var tags = (model.Tags ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (tags.Count > MaximumTags)
        {
            errors.Add((nameof(model.Tags), S["A credential has at most {0} tags.", MaximumTags]));
        }

        var kinds = _ruleKinds.Select(kind => kind.Kind).ToHashSet(StringComparer.Ordinal);
        var rules = new List<CredentialAwardRule>();

        foreach (var row in model.Rules ?? [])
        {
            if (string.IsNullOrWhiteSpace(row?.Value))
            {
                continue;
            }

            var separator = row.Value.IndexOf('|', StringComparison.Ordinal);
            var kind = separator > 0 ? row.Value.Substring(0, separator) : null;
            var target = separator > 0 ? row.Value.Substring(separator + 1) : null;

            if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(target) || !kinds.Contains(kind))
            {
                errors.Add((nameof(model.Rules), S["A rule is not one the site offers. Pick it again."]));

                continue;
            }

            if (!rules.Any(rule => rule.Kind == kind && rule.TargetId == target))
            {
                rules.Add(new CredentialAwardRule { Kind = kind, TargetId = target });
            }
        }

        var alignments = new List<CredentialAlignment>();

        foreach (var row in (model.Alignments ?? []).Where(row => row is not null && !row.IsEmpty))
        {
            if (string.IsNullOrWhiteSpace(row.TargetName) ||
                !Uri.TryCreate(row.TargetUrl?.Trim(), UriKind.Absolute, out var url) ||
                (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                errors.Add((nameof(model.Alignments), S["An alignment needs a name and an http or https address."]));

                continue;
            }

            alignments.Add(new CredentialAlignment
            {
                TargetName = row.TargetName.Trim(),
                TargetUrl = url.ToString(),
                TargetFramework = Trim(row.TargetFramework),
                TargetCode = Trim(row.TargetCode),
                TargetType = Trim(row.TargetType),
            });
        }

        part.Description = model.Description?.Trim();
        part.Criteria = model.Criteria?.Trim();
        part.AchievementType = achievementType;
        part.Tags = tags;
        part.ValidityMonths = model.ValidityMonths;
        part.SkillId = Trim(model.SkillId);
        part.CertificationId = Trim(model.CertificationId);
        part.Rules = rules;
        part.Alignments = alignments;

        return errors;
    }

    /// <summary>
    /// Fills the editor's values from a part.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The values.</returns>
    public static CredentialDefinitionPartViewModel ToModel(CredentialDefinitionPart part)
        => new()
        {
            Description = part?.Description,
            Criteria = part?.Criteria,
            AchievementType = string.IsNullOrEmpty(part?.AchievementType) ? "Badge" : part.AchievementType,
            Tags = string.Join(", ", part?.Tags ?? []),
            ValidityMonths = part?.ValidityMonths,
            SkillId = part?.SkillId,
            CertificationId = part?.CertificationId,
            Rules = (part?.Rules ?? []).Select(rule => new CredentialRuleRow { Value = $"{rule.Kind}|{rule.TargetId}" }).ToList(),
            Alignments = (part?.Alignments ?? []).Select(alignment => new CredentialAlignmentRow
            {
                TargetName = alignment.TargetName,
                TargetUrl = alignment.TargetUrl,
                TargetFramework = alignment.TargetFramework,
                TargetCode = alignment.TargetCode,
                TargetType = alignment.TargetType,
            }).ToList(),
        };

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
