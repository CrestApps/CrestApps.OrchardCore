using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Users.Core.Audiences;

/// <summary>
/// The rules of the audience editor, for the Audiences page and the AI tools alike: a new audience needs a technical
/// name no other audience has and a name people see, and an audience something uses (an
/// <see cref="IUserAudienceUsage"/>, such as a required learning rule) is not deleted.
/// </summary>
public sealed class UserAudienceEditor
{
    private readonly IUserAudienceService _audiences;
    private readonly IEnumerable<IUserAudienceUsage> _usages;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserAudienceEditor"/> class.
    /// </summary>
    /// <param name="audiences">The audience service.</param>
    /// <param name="usages">What uses audiences.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UserAudienceEditor(
        IUserAudienceService audiences,
        IEnumerable<IUserAudienceUsage> usages,
        IStringLocalizer<UserAudienceEditor> stringLocalizer)
    {
        _audiences = audiences;
        _usages = usages;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks what the editor checks before an audience is saved: a new one may not take the technical name of another,
    /// and every audience needs a name people see. The definition's texts and rule values are trimmed first.
    /// </summary>
    /// <param name="definition">The audience.</param>
    /// <param name="isNew">Whether the audience is being created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problems, each with the field it is about; empty when there is none.</returns>
    public async Task<IReadOnlyList<ValidationResult>> ValidateAsync(UserAudienceDefinition definition, bool isNew, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        Normalize(definition);

        var errors = new List<ValidationResult>();

        if (isNew && await _audiences.FindDefinitionAsync(definition.Name, cancellationToken) is not null)
        {
            errors.Add(new ValidationResult(S["Another audience has this technical name."], [nameof(UserAudienceDefinition.Name)]));
        }

        if (string.IsNullOrWhiteSpace(definition.DisplayName))
        {
            errors.Add(new ValidationResult(S["The name is required."], [nameof(UserAudienceDefinition.DisplayName)]));
        }

        return errors;
    }

    /// <summary>
    /// Validates an audience as the editor does and saves it through <see cref="IUserAudienceService.SaveDefinitionAsync"/>,
    /// which checks the technical name and the rules.
    /// </summary>
    /// <param name="definition">The audience.</param>
    /// <param name="isNew">Whether the audience is being created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused; empty when it was saved.</returns>
    public async Task<IReadOnlyList<string>> SaveAsync(UserAudienceDefinition definition, bool isNew, CancellationToken cancellationToken = default)
    {
        var problems = await ValidateAsync(definition, isNew, cancellationToken);

        if (problems.Count > 0)
        {
            return [.. problems.Select(problem => problem.ErrorMessage)];
        }

        return await _audiences.SaveDefinitionAsync(definition, cancellationToken);
    }

    /// <summary>
    /// Lists what uses an audience, by names an administrator recognizes.
    /// </summary>
    /// <param name="name">The audience's technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names; empty when nothing uses it.</returns>
    public async Task<IReadOnlyList<string>> ListUsesAsync(string name, CancellationToken cancellationToken = default)
    {
        var uses = new List<string>();

        if (string.IsNullOrWhiteSpace(name))
        {
            return uses;
        }

        foreach (var usage in _usages)
        {
            uses.AddRange(await usage.ListUsesAsync(name.Trim(), cancellationToken) ?? []);
        }

        return uses;
    }

    /// <summary>
    /// Deletes an audience an administrator defined, unless something uses it: deleting it would make, for example, a
    /// required learning rule release everyone and require them again with new due dates when it comes back.
    /// </summary>
    /// <param name="name">The audience's technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was deleted, and what uses it when it was not.</returns>
    public async Task<UserAudienceDeletion> DeleteAsync(string name, CancellationToken cancellationToken = default)
    {
        var uses = await ListUsesAsync(name, cancellationToken);

        if (uses.Count > 0)
        {
            return new UserAudienceDeletion(false, uses);
        }

        return new UserAudienceDeletion(await _audiences.DeleteDefinitionAsync(name, cancellationToken), []);
    }

    private static void Normalize(UserAudienceDefinition definition)
    {
        definition.Name = definition.Name?.Trim();
        definition.DisplayName = string.IsNullOrWhiteSpace(definition.DisplayName) ? null : definition.DisplayName.Trim();
        definition.Description = string.IsNullOrWhiteSpace(definition.Description) ? null : definition.Description.Trim();
        definition.Rules = (definition.Rules ?? [])
            .Where(rule => rule is not null && !string.IsNullOrWhiteSpace(rule.Source))
            .Select(rule => new UserAudienceRule
            {
                Source = rule.Source.Trim(),
                Values = rule.Values?
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToList() ?? [],
                Number = rule.Number,
            })
            .ToList();
    }
}

/// <summary>
/// The outcome of deleting an audience.
/// </summary>
/// <param name="Deleted">Whether it was deleted; <see langword="false"/> when something uses it, or when no audience an
/// administrator defined has the name.</param>
/// <param name="Uses">What uses it, when that kept it; empty otherwise.</param>
public sealed record UserAudienceDeletion(bool Deleted, IReadOnlyList<string> Uses);
