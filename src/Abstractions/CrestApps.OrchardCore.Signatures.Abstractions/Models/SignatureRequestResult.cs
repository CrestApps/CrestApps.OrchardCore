namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// What a signature request command did.
/// </summary>
public sealed class SignatureRequestResult
{
    private readonly List<string> _errors = [];
    private readonly Dictionary<string, string> _errorMembers = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the request.
    /// </summary>
    public SignatureRequest Request { get; set; }

    /// <summary>
    /// Gets or sets the address of the signing link, when the command made one.
    /// </summary>
    public string SignUrl { get; set; }

    /// <summary>
    /// Gets or sets the token of the signing link, when the command made one.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets whether the command e-mailed the link to the signer.
    /// </summary>
    public bool EmailSent { get; set; }

    /// <summary>
    /// Gets or sets what the link opened, when the command read one.
    /// </summary>
    public SignatureLinkState LinkState { get; set; }

    /// <summary>
    /// Gets why the command failed.
    /// </summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>
    /// Gets whether the command did what it was asked.
    /// </summary>
    public bool Succeeded => _errors.Count == 0;

    /// <summary>
    /// Records why the command failed.
    /// </summary>
    /// <param name="error">The reason.</param>
    /// <returns>The result.</returns>
    public SignatureRequestResult Fail(string error)
    {
        _errors.Add(error);

        return this;
    }

    /// <summary>
    /// Records why the command failed, and which value it is about.
    /// </summary>
    /// <param name="error">The reason.</param>
    /// <param name="memberName">The name of the property with the value, such as the one of a <see cref="SignatureSubmission"/>.</param>
    /// <returns>The result.</returns>
    public SignatureRequestResult Fail(string error, string memberName)
    {
        _errorMembers[error] = memberName;

        return Fail(error);
    }

    /// <summary>
    /// Gets the name of the property an error is about, so a form can show it beside the field.
    /// </summary>
    /// <param name="error">One of the <see cref="Errors"/>.</param>
    /// <returns>The name, or an empty string for an error about no single value.</returns>
    public string GetMemberName(string error)
        => _errorMembers.GetValueOrDefault(error, string.Empty);
}
