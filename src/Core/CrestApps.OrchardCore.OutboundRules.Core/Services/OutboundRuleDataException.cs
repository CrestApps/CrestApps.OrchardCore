namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// The rule data can't be used: a file is malformed or contradicts another.
/// </summary>
public sealed class OutboundRuleDataException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleDataException"/> class.
    /// </summary>
    /// <param name="problems">What is wrong, one line for each problem.</param>
    public OutboundRuleDataException(IReadOnlyList<string> problems)
        : base("The outbound rule data can't be used:" + Environment.NewLine + string.Join(Environment.NewLine, problems))
    {
        Problems = problems;
    }

    /// <summary>
    /// Gets what is wrong.
    /// </summary>
    public IReadOnlyList<string> Problems { get; }
}
