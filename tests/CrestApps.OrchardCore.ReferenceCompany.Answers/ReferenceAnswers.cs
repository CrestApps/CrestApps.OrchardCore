namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about the reference company at its moment, worked out from the source tables alone. This project has no
/// reference to any module, so a wrong number in a module can't be repeated here by using its code.
/// </summary>
public sealed class ReferenceAnswers
{
    private readonly Lazy<SalesAnswers> _sales;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReferenceAnswers"/> class.
    /// </summary>
    /// <param name="tables">The source tables.</param>
    /// <param name="moment">The local time the answers are for, or <see langword="null"/> for the company's usual moment.</param>
    public ReferenceAnswers(ReferenceTables tables, DateTime? moment = null)
    {
        ArgumentNullException.ThrowIfNull(tables);

        Moment = moment ?? ReferenceCompanyOptions.DefaultMoment;
        _sales = new Lazy<SalesAnswers>(() => new SalesAnswers(tables, Moment));
    }

    /// <summary>
    /// Gets the local time the answers are for.
    /// </summary>
    public DateTime Moment { get; }

    /// <summary>
    /// Gets the answers about products, stock, orders, returns and gift cards.
    /// </summary>
    public SalesAnswers Sales => _sales.Value;
}
