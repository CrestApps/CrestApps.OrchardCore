using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The manual filing channel: it hands over the file to download and file on the agency's site, and the person records
/// the agency's answer and confirmation number.
/// </summary>
public sealed class ManualEFileTransport : IEFileTransport
{
    /// <summary>
    /// The stored name.
    /// </summary>
    public const string TransportName = "Manual";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<ManualEFileTransport>("Download and file by hand");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManualEFileTransport"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ManualEFileTransport(IStringLocalizer<ManualEFileTransport> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => TransportName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName
        => _displayName;

    /// <inheritdoc />
    public bool IsManual
        => true;

    /// <inheritdoc />
    public bool SupportsTestSubmissions
        => false;

    /// <inheritdoc />
    public bool CanSend(EFileTarget target, string format)
        => true;

    /// <inheritdoc />
    public Task<EFileTransportResult> SendAsync(EFileSubmission submission, EFilePayload payload, CancellationToken cancellationToken = default)
    {
        var result = new EFileTransportResult { Status = EFileSubmissionStatus.Submitted };

        result.Messages.Add(S["Download the file, file it on the agency's site, then record the agency's answer."]);

        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<EFileTransportResult> CheckAsync(EFileSubmission submission, CancellationToken cancellationToken = default)
        => Task.FromResult(new EFileTransportResult { Status = EFileSubmissionStatus.Submitted });
}
