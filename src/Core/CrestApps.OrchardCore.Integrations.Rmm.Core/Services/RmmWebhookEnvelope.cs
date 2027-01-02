using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// The inbox payload of an RMM webhook: the connection and the body the tool sent.
/// </summary>
internal sealed class RmmWebhookEnvelope
{
    [JsonPropertyName("connectionId")]
    public string ConnectionId { get; set; }

    [JsonPropertyName("body")]
    public string Body { get; set; }

    public static string Write(string connectionId, string body)
        => JsonSerializer.Serialize(new RmmWebhookEnvelope { ConnectionId = connectionId, Body = body });

    public static RmmWebhookEnvelope Read(string payload)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RmmWebhookEnvelope>(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
