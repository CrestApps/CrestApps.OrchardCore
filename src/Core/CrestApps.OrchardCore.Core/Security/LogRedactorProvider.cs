using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Erases every value before it reaches a log, whatever its classification.
/// </summary>
internal sealed class LogRedactorProvider : IRedactorProvider
{
    /// <inheritdoc/>
    public Redactor GetRedactor(DataClassificationSet classifications)
        => ErasingRedactor.Instance;
}
