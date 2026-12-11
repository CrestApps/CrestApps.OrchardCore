using CrestApps.Core.AI;
using CrestApps.OrchardCore.Users.AI;
using CrestApps.OrchardCore.Users.AI.Audiences;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers the user name AI tool whenever the User Display Name and AI features are on. It needs <c>EditUsers</c> on the
/// user, as the user editor's name card does.
/// </summary>
[Feature(UsersConstants.Feature.DisplayName)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class DisplayNameAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisplayNameAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DisplayNameAIToolsStartup(IStringLocalizer<DisplayNameAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetUserDisplayNameTool>(SetUserDisplayNameTool.TheName)
            .WithTitle(S["Set User Display Name"])
            .WithDescription(S["Sets a user's first, middle, last and display name. Use it after searchForUsers; it applies the required-field rules from the User Display Name settings and fails when a required part is missing."])
            .WithCategory(S["Users"])
            .Selectable();
    }
}

/// <summary>
/// Registers the user avatar AI tool whenever the User Avatar and AI features are on. It needs <c>ManageMedia</c> and
/// <c>EditUsers</c> on the user, as the user editor's avatar card does.
/// </summary>
[Feature(UsersConstants.Feature.Avatars)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AvatarAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AvatarAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AvatarAIToolsStartup(IStringLocalizer<AvatarAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetUserAvatarTool>(SetUserAvatarTool.TheName)
            .WithTitle(S["Set User Avatar"])
            .WithDescription(S["Sets or clears a user's avatar from a media library path. The file must already be in the media library and have an allowed image extension; clearing fails when avatars are required."])
            .WithCategory(S["Users"])
            .Selectable();
    }
}

/// <summary>
/// Registers the party search AI tool whenever the Users Core Components and AI features are on; that feature registers
/// the party directory with its user source, and other modules add their kinds. The tool searches only the kinds the
/// caller may see.
/// </summary>
[Feature(UsersConstants.Feature.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PartiesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartiesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PartiesAIToolsStartup(IStringLocalizer<PartiesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<FindPartyTool>(FindPartyTool.TheName)
            .WithTitle(S["Find Party"])
            .WithDescription(S["Finds people and organizations by name across every party kind (users, customers, business accounts, CRM contacts, staff) in one search, and says which kind each one is. Use it first when the user names someone and the kind is not clear."])
            .WithCategory(S["Users"])
            .Selectable();
    }
}

/// <summary>
/// Registers the audience AI tools whenever the User Audiences and AI features are on: list audiences and their rules,
/// the rule sources and their values, save and delete the audiences administrators define, preview their people and
/// check one person. Each needs <c>ManageUserAudiences</c>, as the Audiences pages do; the delete asks for approval.
/// </summary>
[Feature(UsersConstants.Feature.Audiences)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AudiencesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudiencesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AudiencesAIToolsStartup(IStringLocalizer<AudiencesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListUserAudiencesTool>(ListUserAudiencesTool.TheName)
            .WithTitle(S["List User Audiences"])
            .WithDescription(S["Lists the user audiences and whether each was made in the admin or comes from a module; with a name, returns its join (All or Any) and its rules."])
            .WithCategory(S["Audiences"])
            .Selectable();

        services.AddCoreAITool<ListAudienceRuleOptionsTool>(ListAudienceRuleOptionsTool.TheName)
            .WithTitle(S["List Audience Rule Options"])
            .WithDescription(S["Lists the kinds of audience rule (such as role, team, cohort, skill holder or hire date), the values each accepts and what its number means."])
            .WithCategory(S["Audiences"])
            .Selectable();

        services.AddCoreAITool<SaveUserAudienceTool>(SaveUserAudienceTool.TheName)
            .WithTitle(S["Save User Audience"])
            .WithDescription(S["Creates or changes a user audience defined in the admin: its names, description, All or Any, and its rules."])
            .WithCategory(S["Audiences"])
            .Selectable();

        services.AddCoreAITool<DeleteUserAudienceTool>(DeleteUserAudienceTool.TheName)
            .WithTitle(S["Delete User Audience"])
            .WithDescription(S["Deletes a user audience defined in the admin; refused while something uses it, such as required learning."])
            .WithCategory(S["Audiences"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ListAudienceMembersTool>(ListAudienceMembersTool.TheName)
            .WithTitle(S["List Audience Members"])
            .WithDescription(S["Previews who is in a user audience now (name, user name, e-mail), with paging."])
            .WithCategory(S["Audiences"])
            .Selectable();

        services.AddCoreAITool<CheckAudienceMembershipTool>(CheckAudienceMembershipTool.TheName)
            .WithTitle(S["Check Audience Membership"])
            .WithDescription(S["Tells whether one user is in a user audience and which of its rules they match."])
            .WithCategory(S["Audiences"])
            .Selectable();
    }
}

/// <summary>
/// Registers the cohort AI tools whenever the Cohorts and AI features are on: list cohorts and their people, create or
/// rename a cohort, add and remove people, and delete a cohort nothing uses. Each needs <c>ManageCohorts</c>, as the
/// Cohorts pages do; the delete asks for approval.
/// </summary>
[Feature(UsersConstants.Feature.Cohorts)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CohortsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CohortsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CohortsAIToolsStartup(IStringLocalizer<CohortsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListCohortsTool>(ListCohortsTool.TheName)
            .WithTitle(S["List Cohorts"])
            .WithDescription(S["Lists cohorts with search and member counts, or the cohorts one user is in."])
            .WithCategory(S["Cohorts"])
            .Selectable();

        services.AddCoreAITool<ListCohortMembersTool>(ListCohortMembersTool.TheName)
            .WithTitle(S["List Cohort Members"])
            .WithDescription(S["Lists the people in a cohort with when and by whom each was added."])
            .WithCategory(S["Cohorts"])
            .Selectable();

        services.AddCoreAITool<SaveCohortTool>(SaveCohortTool.TheName)
            .WithTitle(S["Save Cohort"])
            .WithDescription(S["Creates a cohort, or renames one and changes its description."])
            .WithCategory(S["Cohorts"])
            .Selectable();

        services.AddCoreAITool<AddCohortMembersTool>(AddCohortMembersTool.TheName)
            .WithTitle(S["Add Cohort Members"])
            .WithDescription(S["Adds people to a cohort by user name or e-mail; features linked to the cohort act on the people who joined."])
            .WithCategory(S["Cohorts"])
            .Selectable();

        services.AddCoreAITool<RemoveCohortMembersTool>(RemoveCohortMembersTool.TheName)
            .WithTitle(S["Remove Cohort Members"])
            .WithDescription(S["Removes people from a cohort; features linked to the cohort act on the people who left."])
            .WithCategory(S["Cohorts"])
            .Selectable();

        services.AddCoreAITool<DeleteCohortTool>(DeleteCohortTool.TheName)
            .WithTitle(S["Delete Cohort"])
            .WithDescription(S["Deletes a cohort and its member list; refused while something uses it, such as a linked course or an audience rule."])
            .WithCategory(S["Cohorts"])
            .AsDestructive()
            .Selectable();
    }
}
