---
sidebar_label: Roles
sidebar_position: 3
title: Enhanced Roles
description: Extends the Orchard Core Roles module with additional reusable components like RolePickerPart.
---

| | |
| --- | --- |
| **Feature Name** | Enhanced Roles |
| **Feature ID** | `CrestApps.OrchardCore.Roles` |

Provides a way to enhance the role management experience.

## RolePickerPart

The video below shows adding the Role Picker part to a content type and its settings.

<YouTube video="content-access-control" title="Video of adding the Role Picker part to a content type and its settings (recorded on a later version)" start={89} end={144} />

This video was recorded on a later version; some names and screens differ.

This adds a role-picker to any content type. You can use the Orchard Core content types UI to add it to any content type, or you can do it via code using a migration. For example:

```csharp
internal sealed class CustomContentTypeMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public CustomContentTypeMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    public async Task<int> CreateAsync()
    {
        await _contentDefinitionManager.AlterTypeDefinitionAsync("CustomContentType", type => type
            .WithPart<RolePickerPart>(part => part
                .WithDisplayName("Roles")
                .WithSettings(new RolePickerPartSettings()
                {
                    AllowSelectMultiple = true,
                    Required = true,
                    Hint = "Select one or more roles",
                    ExcludedRoles = ["Authenticated", "Anonymous"],
                })
            )
        );

        return 1;
    }
}
```

Finally, register this migration:

```csharp
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<CustomContentTypeMigrations>();
    }
}
```
