using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.AI;

/// <summary>
/// Shows an e-mail address's sending health as its E-mail card does: bounces, complaints and blocks, the health level,
/// whether sending is paused and why, the warm-up and today's limit, the last mailbox success or error, and whether the
/// address can send bulk mail (broadcasts and newsletters), which needs what mailbox providers require, such as the
/// one-click unsubscribe headers.
/// </summary>
internal sealed class GetEmailAddressHealthTool : EmailAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getEmailAddressHealth";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "address": {
          "type": "string",
          "description": "The e-mail address of the business, or its ID (listRecords with the kind omnichannelAddress)."
        }
      },
      "required": ["address"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows an e-mail address's sending health: bounces, complaints and blocks, health level, whether sending is paused and why, warm-up, sent today against today's limit, the last mailbox success or error, and whether it can send bulk mail.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var given = ReadString(arguments, "address");
        var endpoint = await FindEmailAddressAsync(services, given, cancellationToken);

        if (endpoint is null)
        {
            return AddressNotFound("read", given);
        }

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var health = await services.GetRequiredService<IEmailSendingGovernor>().GetHealthAsync(endpoint, settings, cancellationToken);
        var localClock = services.GetService<ILocalClock>();
        var bulkProblem = await services.GetServices<IBulkSendCheck>().FindProblemAsync(EmailChannelConstants.ChannelName, endpoint.Value, cancellationToken);
        var syncStates = services.GetService<CrestApps.Core.Services.ICatalog<EmailMailboxSyncState>>();
        var syncState = syncStates is null ? null : await syncStates.FindByIdAsync(endpoint.ItemId, cancellationToken);

        return Json(new
        {
            address = new { id = endpoint.ItemId, value = endpoint.Value, displayText = endpoint.DisplayText },
            level = health.Level.ToString(),
            sent = health.Sent,
            hardBounces = health.HardBounces,
            softBounces = health.SoftBounces,
            complaints = health.Complaints,
            blocks = health.Blocks,
            bounceRate = health.BounceRate,
            complaintRate = health.ComplaintRate,
            sentLastHour = health.SentLastHour,
            sentLastDay = health.SentLastDay,
            dailyLimit = health.DailyLimit,
            warmingUp = health.IsWarmingUp,
            paused = health.IsPaused,
            pauseReason = health.IsPaused ? health.State?.PauseReason : null,
            pausedUntil = health.IsPaused ? await ToLocalAsync(localClock, health.State?.PausedUntilUtc) : null,
            canSendBulkMail = bulkProblem is null,
            bulkMailProblem = bulkProblem,
            mailboxLastSucceeded = await ToLocalAsync(localClock, syncState?.LastSucceededUtc),
            mailboxLastError = syncState?.ConsecutiveFailures > 0 ? syncState.LastError : null,
            note = health.IsPaused ? "Bulk sending from this address is paused. resumeEmailBulkSending resumes it." : null,
        });
    }
}

/// <summary>
/// Resumes bulk sending from an address that was paused for poor health, as the E-mail card's Resume Bulk Sending box
/// does; the mail held back asks for new turns.
/// </summary>
internal sealed class ResumeEmailBulkSendingTool : EmailAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "resumeEmailBulkSending";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "address": {
          "type": "string",
          "description": "The e-mail address of the business, or its ID."
        }
      },
      "required": ["address"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Resumes bulk sending from an e-mail address that was paused for poor health; the mail it held back is sent again within its limits. Read getEmailAddressHealth first: sending more from an address with many bounces or complaints can get it blocked.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var given = ReadString(arguments, "address");
        var endpoint = await FindEmailAddressAsync(services, given, cancellationToken);

        if (endpoint is null)
        {
            return AddressNotFound("resumed", given);
        }

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var health = await services.GetRequiredService<IEmailSendingGovernor>().GetHealthAsync(endpoint, settings, cancellationToken);

        if (!health.IsPaused)
        {
            return $"Nothing was resumed: bulk sending from {endpoint.Value} is not paused.";
        }

        await services.GetRequiredService<EmailAddressSettingsEditor>().ResumeBulkSendingAsync(endpoint, cancellationToken);

        return Json(new
        {
            resumed = endpoint.Value,
            note = "Bulk sending is resumed and the mail held back is sent again within the address's limits. If bounces or complaints keep coming, it pauses again.",
        });
    }
}

/// <summary>
/// Tests an e-mail address's stored SMTP or IMAP connection, as the E-mail card's Test buttons do with the settings it
/// saved: the stored password is only ever sent to the server it was saved for, and never shown.
/// </summary>
internal sealed class TestEmailAddressConnectionTool : EmailAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "testEmailAddressConnection";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "address": {
          "type": "string",
          "description": "The e-mail address of the business, or its ID."
        },
        "connection": {
          "type": "string",
          "enum": ["smtp", "imap"],
          "description": "smtp tests sending, imap tests reading the mailbox. Defaults to smtp."
        }
      },
      "required": ["address"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Tests an e-mail address's saved SMTP (sending) or IMAP (mailbox) connection with its stored password and returns whether the server accepted it, or the error. The password is never shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var given = ReadString(arguments, "address");
        var endpoint = await FindEmailAddressAsync(services, given, cancellationToken);

        if (endpoint is null)
        {
            return AddressNotFound("tested", given);
        }

        var isImap = string.Equals(ReadString(arguments, "connection"), "imap", StringComparison.OrdinalIgnoreCase);
        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();
        var server = isImap ? settings.Mailbox?.Server : settings.Smtp;

        if (server is null || !server.IsConfigured)
        {
            return $"Nothing was tested: {endpoint.Value} has no {(isImap ? "IMAP mailbox" : "SMTP server")} set. Set it with saveEmailAddressSettings, and type its password on the address's page.";
        }

        var tester = services.GetRequiredService<IEmailConnectionTester>();
        var error = isImap
            ? await tester.TestImapAsync(settings.Mailbox, cancellationToken)
            : await tester.TestSmtpAsync(server, cancellationToken);

        return Json(new
        {
            address = endpoint.Value,
            connection = isImap ? "imap" : "smtp",
            host = server.Host,
            succeeded = error is null,
            message = error ?? (isImap ? "The mailbox opened successfully." : "The SMTP server accepted the sign-in."),
        });
    }
}

/// <summary>
/// Changes an e-mail address's settings with the rules of its E-mail card (<see cref="EmailAddressSettingsEditor"/>):
/// sender name, transport or provider, SMTP and IMAP servers, default subject, signature, unsubscribe link, inbound
/// mode and mailbox folders, sending limits, warm-up and pausing on poor health. Passwords are never typed into the chat:
/// a stored password is kept while the server, port, security and user name stay the same, and changing one of them
/// drops it, so such a change is refused and left to the address's page, where the password is typed again.
/// </summary>
internal sealed class SaveEmailAddressSettingsTool : EmailAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveEmailAddressSettings";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "address": { "type": "string", "description": "The e-mail address of the business, or its ID." },
        "senderName": { "type": "string", "description": "The name recipients see." },
        "transportName": { "type": "string", "description": "How mail is sent: the site's e-mail provider, SMTP or another transport." },
        "providerName": { "type": "string", "description": "With the site's e-mail service: which of its providers." },
        "smtpHost": { "type": "string" },
        "smtpPort": { "type": "integer", "minimum": 0, "maximum": 65535 },
        "smtpSecurity": { "type": "string", "description": "Auto, None, StartTls or SslOnConnect." },
        "smtpUserName": { "type": "string" },
        "defaultSubject": { "type": "string" },
        "signature": { "type": "string" },
        "includeUnsubscribeLink": { "type": "boolean", "description": "Whether bulk mail carries the unsubscribe link and headers; bulk mail needs them." },
        "inboundMode": { "type": "string", "description": "How replies come in: None, Webhook or Mailbox." },
        "imapHost": { "type": "string" },
        "imapPort": { "type": "integer", "minimum": 0, "maximum": 65535 },
        "imapSecurity": { "type": "string", "description": "Auto, None, StartTls or SslOnConnect." },
        "imapUserName": { "type": "string" },
        "mailboxFolder": { "type": "string" },
        "afterProcessing": { "type": "string", "description": "What happens to a read message: MarkAsRead or MoveToFolder." },
        "processedFolder": { "type": "string" },
        "initialLookbackDays": { "type": "integer", "minimum": 0, "maximum": 30 },
        "maxPerHour": { "type": "integer", "minimum": 0, "description": "0 for no limit." },
        "maxPerDay": { "type": "integer", "minimum": 0 },
        "maxPerHourPerDomain": { "type": "integer", "minimum": 0 },
        "minimumSecondsBetweenSends": { "type": "integer", "minimum": 0 },
        "warmUp": { "type": "boolean", "description": "Ramp the daily limit up from warmUpFirstDayLimit; turning it on starts the ramp today." },
        "warmUpFirstDayLimit": { "type": "integer", "minimum": 0 },
        "pauseOnPoorHealth": { "type": "boolean" }
      },
      "required": ["address"],
      "additionalProperties": false
    }
    """);

    private static readonly HashSet<string> _settableKeys = _jsonSchema.GetProperty("properties")
        .EnumerateObject()
        .Select(property => property.Name)
        .ToHashSet(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions _readOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes an e-mail address's settings: sender name, transport or provider, SMTP and IMAP host, port, security and user, default subject, signature, unsubscribe link, inbound mode and mailbox folders, limits per hour, day and domain, warm-up and pausing on poor health. Values left out stay as they are. Passwords are never typed here: changing a server, port, security or user name drops the stored password, so that change is made on the address's page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => key.Contains("password", StringComparison.OrdinalIgnoreCase)))
        {
            return "Nothing was saved: passwords are never typed into the chat. Type it on the address's page.";
        }

        // Only the settings the schema offers are laid over the card's values; any other field of the card, such as
        // the trusted authentication server or the warm-up start, is left to the address's page.
        var unknown = arguments.Keys.Where(key => !_settableKeys.Contains(key)).ToList();

        if (unknown.Count > 0)
        {
            return $"Nothing was saved: {string.Join(", ", unknown)} can't be changed here. Change it on the address's page.";
        }

        var given = ReadString(arguments, "address");
        var endpoint = await FindEmailAddressAsync(services, given, cancellationToken);

        if (endpoint is null)
        {
            return AddressNotFound("saved", given);
        }

        // The card's values as stored, with the ones given laid over them, so what is left out stays as it is.
        var model = new EmailAddressSettingsViewModel();
        EmailAddressSettingsEditor.Populate(model, endpoint);

        var values = JsonSerializer.SerializeToNode(model, _readOptions) as JsonObject;

        foreach (var (key, value) in ReadObject(arguments))
        {
            if (key != "address")
            {
                values[char.ToUpperInvariant(key[0]) + key[1..]] = value?.DeepClone();
            }
        }

        try
        {
            model = values.Deserialize<EmailAddressSettingsViewModel>(_readOptions);
        }
        catch (JsonException)
        {
            return "Nothing was saved: a value is not of the kind its setting takes. Check the enums, such as smtpSecurity Auto, None, StartTls or SslOnConnect.";
        }

        // Passwords are never posted from here: an empty one keeps the stored password while the account stays the same.
        model.SmtpPassword = null;
        model.ImapPassword = null;
        model.ResumeBulkSending = false;

        // The change is made and checked on a copy, so a refused one leaves the stored address as it was.
        var saved = false;
        var working = endpoint.Clone();
        var errors = await services.GetRequiredService<EmailAddressSettingsEditor>().ApplyAsync(working, model, () => saved);

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors.Select(error => error.Message.Value)) + " Change the server on the address's page, where the password is typed.";
        }

        var manager = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
        var validation = await manager.ValidateAsync(working, cancellationToken);

        if (validation is not null && !validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Where(message => !string.IsNullOrWhiteSpace(message)));
        }

        if (working.TryGet<EmailAddressSettings>(out var changed))
        {
            endpoint.Put(changed);
        }

        await manager.UpdateAsync(endpoint, cancellationToken: cancellationToken);
        saved = true;

        return Json(new
        {
            saved = endpoint.Value,
            changed = ReadObject(arguments).Select(pair => pair.Key).Where(key => key != "address"),
            note = "The address's settings are saved. Sending health and limits apply to the next messages; use testEmailAddressConnection to check a server.",
        });
    }
}
