# Users Core Components

Provides user components core services

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Users Core Components | `CrestApps.OrchardCore.Users` | Provides user components core services Enabled by the features that depend on it. |
| User Display Name | `CrestApps.OrchardCore.Users.DisplayName` | Provides a way to change how the user name is displayed. |
| Sign in with an email code | `CrestApps.OrchardCore.Users.EmailCodeSignIn` | Lets people sign in with a code emailed to them instead of a password. Accounts with two-factor sign-in keep using their password. |
| Confirm email ownership | `CrestApps.OrchardCore.Users.EmailOwnership` | Lets a signed-in person confirm, with a code emailed to them, that their email address is theirs, so what was placed with it before, such as guest orders, joins their account. Enabled by the features that depend on it (Sign in with an email code, Customers). |
| User Avatar | `CrestApps.OrchardCore.Users.Avatars` | Provides a way to display an avatar for each user. |
| Session Policy | `CrestApps.OrchardCore.Users.SessionPolicy` | Ends sessions that sit idle or last too long (what an open page asks for on its own, marked `[NotUserActivity]`, is not activity), and sets the password length and the lockout after failed sign-ins. Set it under Settings > Security > Session Policy. Who must sign in with two factors is Orchard Core's own setting, under Settings > Security > User Login. |
| Access Review | `CrestApps.OrchardCore.Users.AccessReview` | A data source for reports and data pipelines with what an access review needs: each user's roles, sign-in factors and last sign-in, the permissions of each role, and the teams, accounts and projects a user belongs to. Read with the `ViewAccessReview` permission. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

The **Reports: access review reports** recipe (`AccessReviewReportBuilderReports`) adds the **User Access Review**,
**Role Permissions Review** and **Membership Review** reports under **Reports > Security**, built on the Access Review
data source.

On the site's pages, Orchard Core's **Profile** user menu item (the user's editor in the admin) shows only to people who
may open the admin; everyone else uses **Account**.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- `OrchardCore.ContentFields`
- `OrchardCore.Users`
- `OrchardCore.Email`
- `OrchardCore.Media`
- `OrchardCore.Roles`
- `OrchardCore.DataPipelines.Core` (Access Review)

## Extension points

- `IDisplayNameProvider` (CrestApps.OrchardCore.Users.Abstractions): Defines the contract for display name provider.
- `IEmailOwnershipConfirmationPage` (CrestApps.OrchardCore.Users.Core): The address of the "Confirm it's you" page for a user whose email isn't proved yet, for a module that hands over what belongs to an address (Customers links to it for every signed-in user whose address isn't proved).
- `IRoleGrantService` (CrestApps.OrchardCore.Users.Abstractions): Puts users in roles on behalf of the things that grant them, such as a membership or a subscription, and keeps a record of each grant by its source.
- `IRoleGrantSource` (CrestApps.OrchardCore.Users.Abstractions): A kind of thing that grants roles through `IRoleGrantService`, such as memberships or subscriptions.
- `IUserSearchService` (CrestApps.OrchardCore.Users.Abstractions): Finds users for user pickers and other lookups, so every module searches users the same way.
- `IAccessReviewSource` (CrestApps.OrchardCore.Users.Abstractions): Lists the memberships (team, account, project...) of a page of users for the Access Review; registered by the module that owns the scope.
- `IUserCacheService` (CrestApps.OrchardCore.Users.Core): Defines the contract for user cache service.
- `IPasswordConfirmation` (CrestApps.OrchardCore.Users.Abstractions) and `[ConfirmPassword]` (CrestApps.OrchardCore.Users.Core): ask the signed-in person for their password before a page shows private data, such as pay; a confirmation holds 10 minutes.

## Documentation

See [Users](../../CrestApps.Docs/docs/modules/users.md) in the technical manual.
