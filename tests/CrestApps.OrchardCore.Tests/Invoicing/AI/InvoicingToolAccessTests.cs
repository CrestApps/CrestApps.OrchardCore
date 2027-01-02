using System.Security.Claims;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// Who may call the invoicing tools whose permission depends on what the call asks for, or that need two permissions:
/// each asks for what the same button of the invoice's or the estimate's page asks for.
/// </summary>
public sealed class InvoicingToolAccessTests
{
    [Theory]
    [InlineData(null, null, "IssueInvoices", true)]
    [InlineData(null, null, "ManageInvoices", false)]
    [InlineData(false, false, "IssueInvoices", true)]
    [InlineData(null, true, "IssueInvoices", false)]
    [InlineData(null, "true", "IssueInvoices", false)]
    [InlineData(null, true, "ManageInvoices", false)]
    [InlineData(null, true, "IssueInvoices,ManageInvoices", true)]
    [InlineData(true, null, "IssueInvoices", true)]
    [InlineData(true, null, "ManageInvoices", true)]
    [InlineData("true", null, "ManageInvoices", true)]
    [InlineData(true, true, "ManageInvoices", true)]
    [InlineData(true, null, "ViewInvoices", false)]
    public async Task IssuingAnInvoice_NeedsThePermissionOfTheButtonTheCallStandsFor(object submitForApproval, object send, string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(held);
        var arguments = new Dictionary<string, object> { ["invoice"] = "INV-1001" };

        if (submitForApproval is not null)
        {
            arguments["submitForApproval"] = submitForApproval;
        }

        if (send is not null)
        {
            arguments["send"] = send;
        }

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(IssueInvoiceTool.TheName, services, arguments);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("void", "VoidInvoices", true)]
    [InlineData("writeOff", "VoidInvoices", true)]
    [InlineData("recordPayment", "RecordInvoicePayments", true)]
    [InlineData(" void ", "VoidInvoices", true)]
    [InlineData("void", "RecordInvoicePayments", false)]
    [InlineData("writeOff", "RecordInvoicePayments", false)]
    [InlineData("recordPayment", "VoidInvoices", false)]
    [InlineData("recordPayment", "ViewInvoices", false)]
    public async Task PreviewingAnAction_NeedsThePermissionOfThatAction(string action, string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(held);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(PreviewInvoiceActionTool.TheName, services, new() { ["invoice"] = "INV-1001", ["action"] = action });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Void")]
    [InlineData("refund")]
    public async Task PreviewingAnActionThatDoesNotExist_IsRefused_AndNamesTheActions(string action)
    {
        // Arrange
        using var services = CreateServices("VoidInvoices,RecordInvoicePayments");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(PreviewInvoiceActionTool.TheName, services, new() { ["invoice"] = "INV-1001", ["action"] = action });

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Equal("The action must be void, writeOff or recordPayment.", decision.Reason);
    }

    [Theory]
    [InlineData("ManageEstimates,ManageInvoices", true)]
    [InlineData("ManageEstimates", false)]
    [InlineData("ManageInvoices", false)]
    public async Task InvoicingAnEstimate_NeedsBothPermissions(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(held);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ConvertEstimateToInvoiceTool.TheName, services, new() { ["estimate"] = "EST-1001", ["conversion"] = "full" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("ManageInvoices,IssueInvoices", true)]
    [InlineData("ManageInvoices", false)]
    [InlineData("IssueInvoices", false)]
    public async Task RevisingAnInvoice_NeedsBothPermissions(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(held);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ReviseInvoiceTool.TheName, services, new() { ["invoice"] = "INV-1001" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("IssueInvoices", true, false, false)]
    [InlineData("ManageInvoices", true, false, false)]
    [InlineData("VoidInvoices", false, true, false)]
    [InlineData("RecordInvoicePayments", false, true, false)]
    [InlineData("ManageEstimates", false, false, false)]
    [InlineData("ManageEstimates,ManageInvoices", true, false, true)]
    public async Task AUser_MayPickATool_WhenTheyMayDoSomethingWithIt(string held, bool issue, bool preview, bool convert)
    {
        // Arrange
        using var services = CreateServices(held);
        var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

        // Act & Assert
        Assert.Equal(issue, await ActivatorUtilities.CreateInstance<IssueInvoicePolicy>(services).CanOfferAsync(user));
        Assert.Equal(preview, await ActivatorUtilities.CreateInstance<PreviewInvoiceActionPolicy>(services).CanOfferAsync(user));
        Assert.Equal(convert, await ActivatorUtilities.CreateInstance<ConvertEstimatePolicy>(services).CanOfferAsync(user));
    }

    private static ServiceProvider CreateServices(string held)
    {
        var permissions = held.Split(',');

        return AgentToolTestContext.CreateServices(authorize: (permission, _) => permissions.Contains(permission.Name)).BuildServiceProvider();
    }
}
