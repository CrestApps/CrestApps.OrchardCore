using System.Reflection;
using CrestApps.OrchardCore.Checkout.BankDebits.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// A form value wins over a route value of the same name: a field called Kind once replaced the kind of the party, so nobody
/// could add an account. What the address says is read from the address.
/// </summary>
public sealed class PartyBankAccountsRouteTests
{
    [Fact]
    public void EveryPartOfTheAddress_IsReadFromTheAddressOnly()
    {
        var parameters = typeof(PartyBankAccountsController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(method => (Method: method, Template: method.GetCustomAttribute<HttpMethodAttribute>()?.Template))
            .Where(action => action.Template is not null)
            .SelectMany(action => action.Method.GetParameters()
                .Where(parameter => action.Template.Contains("{" + parameter.Name + "}", StringComparison.Ordinal)))
            .ToArray();

        Assert.NotEmpty(parameters);
        Assert.All(parameters, parameter => Assert.True(parameter.IsDefined(typeof(FromRouteAttribute)), $"{parameter.Member.Name}: {parameter.Name}"));
    }
}
