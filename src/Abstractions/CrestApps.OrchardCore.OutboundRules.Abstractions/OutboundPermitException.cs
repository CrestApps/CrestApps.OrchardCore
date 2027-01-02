namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// A carrier adapter was asked to reach a number without a permit that allows it. Nothing was sent to the carrier.
/// </summary>
public sealed class OutboundPermitException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPermitException"/> class.
    /// </summary>
    /// <param name="problem">What is wrong with the permit.</param>
    /// <param name="message">The message, which holds no telephone number.</param>
    public OutboundPermitException(OutboundPermitProblem problem, string message)
        : base(message)
    {
        Problem = problem;
    }

    /// <summary>
    /// Gets what is wrong with the permit.
    /// </summary>
    public OutboundPermitProblem Problem { get; }
}
