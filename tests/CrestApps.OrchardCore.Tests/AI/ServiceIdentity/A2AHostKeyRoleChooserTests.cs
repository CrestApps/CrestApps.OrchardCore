using System.Reflection;
using CrestApps.OrchardCore.AI.A2A;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// The A2A host's settings key acts as the role chosen on the settings page, so saving the page applies the chooser rule
/// through the real driver: an editor may choose only a role whose every permission they hold, and never the
/// Administrator role.
/// </summary>
public sealed class A2AHostKeyRoleChooserTests
{
    [Theory]
    [InlineData("Notifier", true, "Notifier")]
    [InlineData("Support", false, null)]
    [InlineData("Administrator", false, null)]
    [InlineData("", true, null)]
    public async Task SavingTheA2AHostKeyRole_AppliesTheChooserRule(string posted, bool valid, string expected)
    {
        // Arrange
        var settings = new A2AHostSettings();
        var driver = new A2AHostKeyIdentityDisplayDriver(
            AIServiceIdentityTests.CreateServices().GetRequiredService<AIServiceIdentityRoles>(),
            TestSecurity.Granting(A2APermissions.ManageA2AHostSettings),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = AIServiceIdentityTests.Editor() } },
            new PassThroughStringLocalizer<A2AHostKeyIdentityDisplayDriver>());
        var updater = new RoleUpdateModel(posted);
        var context = new UpdateEditorContext(Mock.Of<IShape>(), string.Empty, false, string.Empty, Mock.Of<IShapeFactory>(), null, updater);

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.Equal(valid, updater.ModelState.IsValid);
        Assert.Equal(expected, settings.KeyRoleName);
    }

    [Fact]
    public async Task SavingTheA2AHostKeyRole_WithoutTheSettingsPermission_ChangesNothing()
    {
        // Arrange
        var settings = new A2AHostSettings { KeyRoleName = "Notifier" };
        var driver = new A2AHostKeyIdentityDisplayDriver(
            AIServiceIdentityTests.CreateServices().GetRequiredService<AIServiceIdentityRoles>(),
            TestSecurity.Granting(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = AIServiceIdentityTests.Editor() } },
            new PassThroughStringLocalizer<A2AHostKeyIdentityDisplayDriver>());
        var context = new UpdateEditorContext(Mock.Of<IShape>(), string.Empty, false, string.Empty, Mock.Of<IShapeFactory>(), null, new RoleUpdateModel(string.Empty));

        // Act
        var result = await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.Null(result);
        Assert.Equal("Notifier", settings.KeyRoleName);
    }

    private sealed class RoleUpdateModel : IUpdateModel
    {
        private readonly string _roleName;

        public RoleUpdateModel(string roleName)
        {
            _roleName = roleName;
        }

        public ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
            where TModel : class
            => TryUpdateModelAsync(model, string.Empty);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
            where TModel : class
        {
            typeof(TModel).GetProperty(nameof(AIServiceIdentityRoleViewModel.RoleName), BindingFlags.Public | BindingFlags.Instance)?.SetValue(model, _roleName);

            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params System.Linq.Expressions.Expression<Func<TModel, object>>[] includeExpressions)
            where TModel : class
            => TryUpdateModelAsync(model, prefix);

        public bool TryValidateModel(object model)
            => true;

        public bool TryValidateModel(object model, string prefix)
            => true;
    }
}
