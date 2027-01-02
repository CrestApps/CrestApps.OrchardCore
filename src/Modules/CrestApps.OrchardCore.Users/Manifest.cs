using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Users Core Components",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Name = "Users Core Components",
    Id = UsersConstants.Feature.Area,
    Category = "Users",
    Description = "Provides user components core services",
    EnabledByDependencyOnly = true
)]

[assembly: Feature(
    Name = "User Display Name",
    Category = "Users",
    Description = "Provides a way to change how the user name is displayed.",
    Id = UsersConstants.Feature.DisplayName,
    Dependencies =
    [
        OrchardCoreFeatureIds.ContentFields,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "Sign in with an email code",
    Category = "Users",
    Description = "Lets people sign in with a code emailed to them instead of a password. Accounts with two-factor sign-in keep using their password.",
    Id = UsersConstants.Feature.EmailCodeSignIn,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        OrchardCoreFeatureIds.Email,
        UsersConstants.Feature.Area,
        UsersConstants.Feature.EmailOwnership,
    ]
)]

[assembly: Feature(
    Name = "Confirm email ownership",
    Category = "Users",
    Description = "Lets a signed-in person confirm, with a code emailed to them, that their email address is theirs, so what was placed with it before, such as guest orders, joins their account.",
    Id = UsersConstants.Feature.EmailOwnership,
    EnabledByDependencyOnly = true,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        OrchardCoreFeatureIds.Email,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "User Audiences",
    Category = "Users",
    Description = "Lets administrators define audiences, groups of people chosen by rules such as their roles, their team, their hire date or the skills they hold, that other features target, such as required learning.",
    Id = UsersConstants.Feature.Audiences,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        OrchardCoreFeatureIds.Roles,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "Cohorts",
    Category = "Users",
    Description = "Lets administrators keep cohorts, named groups of people added by hand, such as this year's new hires, that other features target: a Cohort member audience rule, and enrollment by cohort in Learning.",
    Id = UsersConstants.Feature.Cohorts,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        UsersConstants.Feature.Audiences,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "Passwords from another system",
    Category = "Users",
    Description = "Lets people who were moved here from another system, such as Moodle, sign in with the password they had there. Their first sign-in replaces it with a password of this site. Passwords nobody used are deleted after 90 days.",
    Id = UsersConstants.Feature.LegacyPasswords,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        UsersConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Name = "My Account",
    Category = "Users",
    Description = "The \"my account\" area on the site (/account): a home page, a menu and a page frame that other modules add their pages to, such as orders or tickets.",
    Id = UsersConstants.Feature.Account,
    Dependencies =
    [
        OrchardCoreFeatureIds.Users,
        UsersConstants.Feature.Area,
    ],
    EnabledByDependencyOnly = true
)]

[assembly: Feature(
    Name = "User Avatar",
    Category = "Users",
    Description = "Provides a way to display an avatar for each user.",
    Id = UsersConstants.Feature.Avatars,
    Dependencies =
    [
        OrchardCoreFeatureIds.Media,
        UsersConstants.Feature.Area,
    ]
)]
