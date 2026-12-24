using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.AI;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The number a dispatcher names is mostly written as people in the country write it, without the country code.
/// </summary>
public sealed class WhereIsMyTechnicianPhoneTests
{
    [Theory]
    [InlineData("en-US", null, "(202) 555-0123", "(202) 555-0123", true)]
    [InlineData("en-US", null, "202-555-0123", "+12025550123", true)]
    [InlineData("en-US", null, "+1 202 555 0123", "(202) 555-0123", true)]
    [InlineData("en-GB", null, "020 7946 0018", "+442079460018", true)]

    // The culture of the site names no country, so the work order's own country counts.
    [InlineData("en", "GB", "020 7946 0018", "+442079460018", true)]
    [InlineData("en", null, "020 7946 0018", "+442079460018", false)]

    // The same digits in another country are another number.
    [InlineData("en-US", "GB", "(202) 555-0123", "+442079460018", false)]
    [InlineData("en-US", null, "hello", "hello", false)]
    public async Task ADispatcher_FindsTheVisit_ByTheNumberAsItIsWrittenInTheCountry(string culture, string country, string named, string contactPhone, bool found)
    {
        // Arrange
        await using var kit = await CreateKitAsync(contactPhone, country);

        // Act
        var result = await InvokeAsync(kit, culture, CalendarTestHarness.User("dispatcher", DispatchPermissions.ViewDispatch.Name), named);

        // Assert
        if (found)
        {
            Assert.Equal("Ana", JsonElement.Parse(result).GetProperty("visits")[0].GetProperty("technician").GetString());
        }
        else
        {
            Assert.StartsWith("No upcoming visit", result, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AVisitor_StillLooksUpOnlyTheNumberOfTheConversation()
    {
        // Arrange
        await using var kit = await CreateKitAsync("(202) 555-0123", country: null);

        // Act
        var chat = await InvokeAsync(kit, "en-US", new ClaimsPrincipal(new ClaimsIdentity()), "(202) 555-0123");

        string stranger;

        using (AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Phone, CustomerAddress = "+12025550199" }))
        {
            stranger = await InvokeAsync(kit, "en-US", new ClaimsPrincipal(new ClaimsIdentity()), "(202) 555-0123");
        }

        // Assert
        Assert.StartsWith("Ask the customer for the link", chat, StringComparison.Ordinal);
        Assert.StartsWith("No upcoming visit", stranger, StringComparison.Ordinal);
    }

    private static async Task<DispatchKit> CreateKitAsync(string contactPhone, string country)
    {
        var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (_, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot, order =>
        {
            order.Contact = new WorkOrderContact { Name = "Pat", Phone = contactPhone };
            order.ServiceAddress = new Address { AddressLine1 = "1 Main St", City = "Boston", Country = country, Latitude = DispatchKit.Depot.Latitude, Longitude = DispatchKit.Depot.Longitude };
        });

        Assert.True((await kit.AssignAsync(visit, DispatchKit.Monday(10), ana)).Succeeded);

        return kit;
    }

    private static Task<string> InvokeAsync(DispatchKit kit, string culture, ClaimsPrincipal user, string phone)
        => kit.Harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            var arguments = new AIFunctionArguments(new Dictionary<string, object> { ["phone"] = JsonSerializer.SerializeToElement(phone) })
            {
                Services = new SiteServices(services, culture),
            };

            return (await new WhereIsMyTechnicianTool().InvokeAsync(arguments))?.ToString();
        });

    // The services of a site with the phone number service and a default culture.
    private sealed class SiteServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly IPhoneNumberService _phoneNumbers = new DefaultPhoneNumberService();
        private readonly ILocalizationService _localization;

        public SiteServices(IServiceProvider services, string culture)
        {
            var localization = new Mock<ILocalizationService>();
            localization.Setup(service => service.GetDefaultCultureAsync()).ReturnsAsync(culture);

            _services = services;
            _localization = localization.Object;
        }

        public object GetService(Type serviceType)
        {
            if (serviceType == typeof(IPhoneNumberService))
            {
                return _phoneNumbers;
            }

            return serviceType == typeof(ILocalizationService) ? _localization : _services.GetService(serviceType);
        }
    }
}
