using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Recipes;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Recipes.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Staff;

/// <summary>
/// The Staff recipe step reads what the Staff deployment step writes, the date of birth included, and keeps a stored
/// date of birth when a recipe exported without sensitive data leaves it out.
/// </summary>
public sealed class StaffRecipeStepTests
{
    [Fact]
    public async Task StaffStep_ImportsTheDateOfBirth_AndKeepsItWhenARecipeLeavesItOut()
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync(services =>
            services.AddScoped(_ => new UserManager<IUser>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null)));

        var withBirthday = JsonNode.Parse("""
            { "name": "Staff", "Staff": [ { "displayName": "Ana Lopez", "employeeNumber": "E100", "dateOfBirth": "1990-04-12" } ] }
            """).AsObject();
        var withoutBirthday = JsonNode.Parse("""
            { "name": "Staff", "Staff": [ { "displayName": "Ana López", "employeeNumber": "E100" } ] }
            """).AsObject();

        // Act
        var firstErrors = await RunAsync(harness, withBirthday);
        var afterFirst = await harness.RunAsync(services => services.GetRequiredService<IStaffMemberManager>().FindByEmployeeNumberAsync("E100"));
        var secondErrors = await RunAsync(harness, withoutBirthday);
        var afterSecond = await harness.RunAsync(services => services.GetRequiredService<IStaffMemberManager>().FindByEmployeeNumberAsync("E100"));

        // Assert
        Assert.Empty(firstErrors);
        Assert.Empty(secondErrors);
        Assert.Equal(new DateOnly(1990, 4, 12), afterFirst.DateOfBirth);
        Assert.Equal("Ana López", afterSecond.DisplayName);
        Assert.Equal(new DateOnly(1990, 4, 12), afterSecond.DateOfBirth);
    }

    private static Task<IList<string>> RunAsync(CalendarTestHarness harness, JsonObject step)
    {
        return harness.RunAsync(async services =>
        {
            var context = new RecipeExecutionContext { Name = StaffConstants.RecipeStepName, Step = step.DeepClone().AsObject() };

            await ActivatorUtilities.CreateInstance<StaffRecipeStep>(services).ExecuteAsync(context);

            return context.Errors;
        });
    }
}
