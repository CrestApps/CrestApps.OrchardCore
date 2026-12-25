using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Handlers;
using CrestApps.OrchardCore.AgenticCommerce.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AgenticCommerce.Drivers;

internal sealed class AgentPlatformDisplayDriver : DisplayDriver<AgentPlatform>
{
    private static readonly LocalizationSource _thePlatformSource = LocalizationSource.Create<AgentPlatformDisplayDriver>("The platform");
    private static readonly LocalizationSource _howItSignsInSource = LocalizationSource.Create<AgentPlatformDisplayDriver>("How it signs in");
    private static readonly LocalizationSource _aCPRequestSignaturesSource = LocalizationSource.Create<AgentPlatformDisplayDriver>("ACP request signatures");
    private static readonly LocalizationSource _embeddedCheckoutSource = LocalizationSource.Create<AgentPlatformDisplayDriver>("Embedded checkout");
    private static readonly LocalizationSource _paymentsAndOrderUpdatesSource = LocalizationSource.Create<AgentPlatformDisplayDriver>("Payments and order updates");

    internal readonly IStringLocalizer S;

    public AgentPlatformDisplayDriver(IStringLocalizer<AgentPlatformDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AgentPlatform platform, BuildDisplayContext context)
    {
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = platform.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("AgentPlatform_Fields_SummaryAdmin", platform)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AgentPlatform_Description_SummaryAdmin", platform)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5")
                .RenderWhen(() => Task.FromResult(!string.IsNullOrWhiteSpace(platform.Description))),
            View("AgentPlatform_DefaultTags_SummaryAdmin", platform)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Protocols:5"),
            View("AgentPlatform_Buttons_SummaryAdmin", platform).Location("Actions:5"),
            View("AgentPlatform_DefaultMeta_SummaryAdmin", platform)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    public override IDisplayResult Edit(AgentPlatform platform, BuildEditorContext context)
    {
        return Combine(
            Initialize<AgentPlatformViewModel>("AgentPlatformFields_Edit", model => Fill(model, platform, context))
                .Location(l => l.Zone("Content", "1").Card(_thePlatformSource, "10")),
            Initialize<AgentPlatformViewModel>("AgentPlatformFieldsSignIn_Edit", model => Fill(model, platform, context))
                .Location(l => l.Zone("Content", "2").Card(_howItSignsInSource, "20")),
            Initialize<AgentPlatformViewModel>("AgentPlatformFieldsSignatures_Edit", model => Fill(model, platform, context))
                .Location(l => l.Zone("Content", "3").Card(_aCPRequestSignaturesSource, "30")),
            Initialize<AgentPlatformViewModel>("AgentPlatformFieldsEmbedding_Edit", model => Fill(model, platform, context))
                .Location(l => l.Zone("Content", "4").Card(_embeddedCheckoutSource, "40")),
            Initialize<AgentPlatformViewModel>("AgentPlatformFieldsPayments_Edit", model => Fill(model, platform, context))
                .Location(l => l.Zone("Content", "5").Card(_paymentsAndOrderUpdatesSource, "50")));
    }

    private void Fill(AgentPlatformViewModel model, AgentPlatform platform, BuildEditorContext context)
    {
        model.ItemId = platform.ItemId;
        model.IsNew = context.IsNew;
        model.Name = platform.Name;
        model.Description = platform.Description;
        model.Enabled = platform.Enabled;
        model.TestMode = platform.TestMode;
        model.Protocols = [.. platform.Protocols ?? []];
        model.OAuthClientId = platform.OAuthClientId;
        model.ProfileUrl = platform.ProfileUrl;
        model.WebhookUrl = platform.WebhookUrl;
        model.AllowedPaymentHandlers = string.Join(Environment.NewLine, platform.AllowedPaymentHandlers ?? []);
        model.AllowedIpRanges = string.Join(Environment.NewLine, platform.AllowedIpRanges ?? []);
        model.EmbeddedCheckoutOrigins = string.Join(Environment.NewLine, platform.EmbeddedCheckoutOrigins ?? []);
        model.AcpOrderCreatedEvent = platform.AcpOrderCreatedEvent;
        model.AcpOrderUpdatedEvent = platform.AcpOrderUpdatedEvent;
        model.AcpRequireSignedRequests = platform.AcpRequireSignedRequests;
        model.AcpSignatureAlgorithm = platform.AcpSignatureAlgorithm ?? AcpRequestSignature.ES256;
        model.AcpSignaturePublicKey = platform.AcpSignaturePublicKey;
        model.AcpSignatureClockSkewSeconds = platform.AcpSignatureClockSkewSeconds;

        // A new platform signs its target too; one saved before versions existed keeps the body-only form until moved.
        model.AcpSignatureVersion = platform.AcpSignatureVersion ?? (context.IsNew ? AcpRequestSignature.BoundVersion : AcpRequestSignature.BodyOnlyVersion);
        model.SignatureVersionOptions =
        [
            new SelectListItem(S["Version 2: the timestamp, method, path and body"], AcpRequestSignature.BoundVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new SelectListItem(S["Version 1: the body only (older platforms)"], AcpRequestSignature.BodyOnlyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ];
        model.SignatureAlgorithmOptions = [.. AcpRequestSignature.Algorithms.Select(algorithm => new SelectListItem(algorithm, algorithm))];
        model.ApiKeyHint = platform.ApiKeyHint;
        model.HasWebhookSecret = !string.IsNullOrEmpty(platform.ProtectedWebhookSecret);
        model.ProtocolOptions =
        [
            new SelectListItem(S["Universal commerce protocol (UCP)"], AgenticCommerceConstants.Protocols.Ucp, platform.Uses(AgenticCommerceConstants.Protocols.Ucp)),
            new SelectListItem(S["Agentic commerce protocol (ACP)"], AgenticCommerceConstants.Protocols.Acp, platform.Uses(AgenticCommerceConstants.Protocols.Acp)),
        ];
    }

    public override async Task<IDisplayResult> UpdateAsync(AgentPlatform platform, UpdateEditorContext context)
    {
        var model = new AgentPlatformViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        platform.Name = model.Name?.Trim();
        platform.Description = model.Description?.Trim();
        platform.Enabled = model.Enabled;
        platform.TestMode = model.TestMode;
        platform.Protocols = (model.Protocols ?? [])
            .Where(protocol => protocol is AgenticCommerceConstants.Protocols.Ucp or AgenticCommerceConstants.Protocols.Acp)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        platform.OAuthClientId = Clean(model.OAuthClientId);
        platform.ProfileUrl = Clean(model.ProfileUrl);
        platform.WebhookUrl = Clean(model.WebhookUrl);
        platform.AllowedPaymentHandlers = Lines(model.AllowedPaymentHandlers);
        platform.AllowedIpRanges = Lines(model.AllowedIpRanges);
        platform.EmbeddedCheckoutOrigins = AgentPlatformHandler.NormalizeOrigins(Lines(model.EmbeddedCheckoutOrigins));
        platform.AcpOrderCreatedEvent = Clean(model.AcpOrderCreatedEvent);
        platform.AcpOrderUpdatedEvent = Clean(model.AcpOrderUpdatedEvent);
        platform.AcpRequireSignedRequests = model.AcpRequireSignedRequests;
        platform.AcpSignatureAlgorithm = Clean(model.AcpSignatureAlgorithm);
        platform.AcpSignaturePublicKey = Clean(model.AcpSignaturePublicKey);
        platform.AcpSignatureClockSkewSeconds = model.AcpSignatureClockSkewSeconds;
        platform.AcpSignatureVersion = model.AcpSignatureVersion is AcpRequestSignature.BodyOnlyVersion or AcpRequestSignature.BoundVersion
            ? model.AcpSignatureVersion
            : AcpRequestSignature.BoundVersion;

        return Edit(platform, context);
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> Lines(string value)
        => (value ?? string.Empty)
            .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
