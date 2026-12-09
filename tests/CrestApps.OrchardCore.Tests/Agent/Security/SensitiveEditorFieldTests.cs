using System.Reflection;
using CrestApps.OrchardCore.Banking.Disbursements.ViewModels;
using CrestApps.OrchardCore.Banking.ViewModels;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using CrestApps.OrchardCore.Payroll.ViewModels;

namespace CrestApps.OrchardCore.Tests.Agent.Security;

/// <summary>
/// Editor fields whose names don't say they hold a secret, but do: a bank account, a routing number, a tax id, or the
/// invoice terms that usually carry the store's bank details. Each is marked <see cref="SensitiveValueAttribute"/>, so
/// the AI tools that replay an editor (site settings, record kinds) only say whether it is set and never take it from
/// the chat. The switches that renew the inbound e-mail webhook key and clear the Mailgun signing key are marked too, so
/// the chat can't break the webhooks or turn off their signature check.
/// </summary>
public sealed class SensitiveEditorFieldTests
{
    public static TheoryData<Type, string> SensitiveFields => new()
    {
        { typeof(InvoicingSettingsViewModel), nameof(InvoicingSettingsViewModel.DefaultTerms) },
        { typeof(BankAccountViewModel), nameof(BankAccountViewModel.AccountNumber) },
        { typeof(BankAccountViewModel), nameof(BankAccountViewModel.RoutingNumber) },
        { typeof(NachaOriginSettingsViewModel), nameof(NachaOriginSettingsViewModel.ImmediateDestination) },
        { typeof(NachaOriginSettingsViewModel), nameof(NachaOriginSettingsViewModel.ImmediateOrigin) },
        { typeof(EmployerViewModel), nameof(EmployerViewModel.TaxId) },
        { typeof(EmployerRegistrationRow), nameof(EmployerRegistrationRow.AccountId) },
        { typeof(PayProfileViewModel), nameof(PayProfileViewModel.TaxId) },
        { typeof(PayProfileTaxIdViewModel), nameof(PayProfileTaxIdViewModel.TaxId) },
        { typeof(EmailInboundSettingsViewModel), nameof(EmailInboundSettingsViewModel.RegenerateWebhookKey) },
        { typeof(EmailInboundSettingsViewModel), nameof(EmailInboundSettingsViewModel.ClearMailgunSigningKey) },
    };

    [Theory]
    [MemberData(nameof(SensitiveFields))]
    public void EditorField_ThatHoldsBankOrTaxDetails_IsMarkedSensitive(Type viewModel, string property)
    {
        // Act
        var marked = viewModel.GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?
            .IsDefined(typeof(SensitiveValueAttribute), inherit: true);

        // Assert
        Assert.True(marked, $"{viewModel.Name}.{property} must be marked [SensitiveValue].");
    }
}
