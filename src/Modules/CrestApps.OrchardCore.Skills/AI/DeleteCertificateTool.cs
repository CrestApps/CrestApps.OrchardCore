using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Skills.AI;

/// <summary>
/// Deletes a certificate through <see cref="ICertificationRecordService.DeleteAsync"/>, as the Certificates page's Delete
/// does. The copy in the media library is not deleted. A certificate the site issued (one with a verification code) is
/// refused, as the Certificates page refuses it: it is withdrawn with setCertificateStatus. It asks for approval.
/// </summary>
internal sealed class DeleteCertificateTool : SkillsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteCertificate";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "certificateId": {
          "type": "string",
          "description": "The id of the certificate to delete, from listCertificates."
        }
      },
      "required": ["certificateId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a certificate record. Use revoke instead to keep the history. A certificate the site issued can't be deleted; withdraw it with setCertificateStatus instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var certificateId = ReadString(arguments, "certificateId");

        if (certificateId is null)
        {
            return "Nothing was deleted: give the certificateId, from listCertificates.";
        }

        var recordService = services.GetRequiredService<ICertificationRecordService>();
        var record = await recordService.FindByIdAsync(certificateId, cancellationToken);

        if (record is null)
        {
            return $"Nothing was deleted: there is no certificate with the id '{certificateId}'. Use listCertificates to find it.";
        }

        // The public verification page vouches for a certificate the site issued, so it is withdrawn and never deleted.
        // The Certificates page refuses it the same way.
        if (!string.IsNullOrEmpty(record.VerificationCode))
        {
            return $"Nothing was deleted: {IssuedCertificateMessage}";
        }

        var deleted = await recordService.DeleteAsync(certificateId, cancellationToken);

        return Json(new
        {
            id = certificateId,
            subjectName = record.SubjectName,
            deleted,
            message = deleted ? "The certificate has been deleted." : "The certificate could not be deleted.",
        });
    }
}
