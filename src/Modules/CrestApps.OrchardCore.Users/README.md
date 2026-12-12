# Users Core Components

Provides user components core services

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Users Core Components | `CrestApps.OrchardCore.Users` | Provides user components core services Enabled by the features that depend on it. |
| User Display Name | `CrestApps.OrchardCore.Users.DisplayName` | Provides a way to change how the user name is displayed. |
| Sign in with an email code | `CrestApps.OrchardCore.Users.EmailCodeSignIn` | Lets people sign in with a code emailed to them instead of a password. Accounts with two-factor sign-in keep using their password. |
| User Avatar | `CrestApps.OrchardCore.Users.Avatars` | Provides a way to display an avatar for each user. |
| Session Policy | `CrestApps.OrchardCore.Users.SessionPolicy` | Ends sessions that sit idle or last too long, and has the holders of chosen permissions and roles sign in with two factors. Set it under Settings > Security > Session Policy. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- `OrchardCore.ContentFields`
- `OrchardCore.Users`
- `OrchardCore.Email`
- `OrchardCore.Media`
- `OrchardCore.Users.2FA`
- `OrchardCore.Roles`

## Extension points

- `IDisplayNameProvider` (CrestApps.OrchardCore.Users.Abstractions): Defines the contract for display name provider.
- `IRoleGrantService` (CrestApps.OrchardCore.Users.Abstractions): Puts users in roles on behalf of the things that grant them, such as a membership or a subscription, and keeps a record of each grant by its source.
- `IRoleGrantSource` (CrestApps.OrchardCore.Users.Abstractions): A kind of thing that grants roles through `IRoleGrantService`, such as memberships or subscriptions.
- `IUserSearchService` (CrestApps.OrchardCore.Users.Abstractions): Finds users for user pickers and other lookups, so every module searches users the same way.
- `IUserCacheService` (CrestApps.OrchardCore.Users.Core): Defines the contract for user cache service.
- `IPasswordConfirmation` (CrestApps.OrchardCore.Users.Abstractions) and `[ConfirmPassword]` (CrestApps.OrchardCore.Users.Core): ask the signed-in person for their password before a page shows private data, such as pay; a confirmation holds 10 minutes.

## Documentation

See [Users](../../CrestApps.Docs/docs/modules/users.md) in the technical manual.
