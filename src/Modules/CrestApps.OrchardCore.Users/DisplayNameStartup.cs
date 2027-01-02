using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Models;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Indexes;
using CrestApps.OrchardCore.Users.Migrations;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentFields.Drivers;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Contents.Drivers;
using OrchardCore.Contents.Models;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users;

[Feature(UsersConstants.Feature.DisplayName)]
public sealed class DisplayNameStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddShapeTableProvider<DisplayNameShapeTableProvider>();

        var oldProvider = services.FirstOrDefault(x => x.ServiceType == typeof(IUserPickerResultProvider) && x.ImplementationType == typeof(DefaultUserPickerResultProvider));

        if (oldProvider is not null)
        {
            services.Remove(oldProvider);
        }

        services.AddScoped<IUserPickerResultProvider, DisplayNameUserPickerResultProvider>();

        services.AddDisplayNameProvider();
        services.AddContentPart<UserFullNamePart>();
        services.AddDisplayDriver<User, UserFullNamePartDisplayDriver>();

        services.AddDataMigration<UserFullNameMigrations>();
        services.AddIndexProvider<UserFullNameIndexProvider>();

        services.AddPermissionProvider<UserDisplayNamePermissionsProvider>();

        services.AddSiteDisplayDriver<DisplayNameSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(DisplayNameSettingsDisplayDriver.GroupId, UserPermissions.ManageDisplaySettings);
        services.AddNavigationProvider<UserDisplayNameAdminMenu>();

        services.AddContentField<UserPickerField>()
            .RemoveDisplayDriver<UserPickerFieldDisplayDriver>()
            .UseDisplayDriver<DisplayNameUserPickerFieldDisplayDriver>(d => !string.Equals(d, "UserNames", StringComparison.OrdinalIgnoreCase));

        services.AddContentPart<CommonPart>()
            .ForEditor<PermissionDefinedEditorDriver>(editor => editor == PermissionDefinedEditorDriver.PermissionDefinedEditor)
            .ForEditor<OwnerEditorDriver>(editor => string.IsNullOrWhiteSpace(editor) || editor.Equals("Standard", StringComparison.OrdinalIgnoreCase));
    }
}
