namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about the reference company at its moment, worked out from the source tables alone. This project has no
/// reference to any module, so a wrong number in a module can't be repeated here by using its code.
/// </summary>
public sealed class ReferenceAnswers
{
    private readonly Lazy<SalesAnswers> _sales;
    private readonly Lazy<MoneyAnswers> _money;
    private readonly Lazy<PeopleAnswers> _people;
    private readonly Lazy<ServiceAnswers> _service;
    private readonly Lazy<CrmAnswers> _crm;
    private readonly Lazy<LearningAnswers> _learning;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReferenceAnswers"/> class.
    /// </summary>
    /// <param name="tables">The source tables.</param>
    /// <param name="moment">The local time the answers are for, or <see langword="null"/> for the company's usual moment. It can't be earlier: the tables tell everything that happened until then.</param>
    public ReferenceAnswers(ReferenceTables tables, DateTime? moment = null)
    {
        ArgumentNullException.ThrowIfNull(tables);

        Moment = moment ?? ReferenceCompanyOptions.DefaultMoment;
        ArgumentOutOfRangeException.ThrowIfLessThan(Moment, ReferenceCompanyOptions.DefaultMoment, nameof(moment));

        _sales = new Lazy<SalesAnswers>(() => new SalesAnswers(tables, Moment));
        _money = new Lazy<MoneyAnswers>(() => new MoneyAnswers(tables, Moment));
        _people = new Lazy<PeopleAnswers>(() => new PeopleAnswers(tables, Moment));
        _service = new Lazy<ServiceAnswers>(() => new ServiceAnswers(tables, Moment));
        _crm = new Lazy<CrmAnswers>(() => new CrmAnswers(tables, Moment));
        _learning = new Lazy<LearningAnswers>(() => new LearningAnswers(tables, Moment));
    }

    /// <summary>
    /// Gets the local time the answers are for.
    /// </summary>
    public DateTime Moment { get; }

    /// <summary>
    /// Gets the answers about products, stock, orders, returns and gift cards.
    /// </summary>
    public SalesAnswers Sales => _sales.Value;

    /// <summary>
    /// Gets the answers about invoices, what customers owe, which invoices may be chased and what November still has to bill.
    /// </summary>
    public MoneyAnswers Money => _money.Value;

    /// <summary>
    /// Gets the answers about hours, pay and time off.
    /// </summary>
    public PeopleAnswers People => _people.Value;

    /// <summary>
    /// Gets the answers about tickets, their targets and free times for a visit.
    /// </summary>
    public ServiceAnswers Service => _service.Value;

    /// <summary>
    /// Gets the answers about leads, who may be contacted, opportunities and planned activities.
    /// </summary>
    public CrmAnswers Crm => _crm.Value;

    /// <summary>
    /// Gets the answers about required training, courses and certificates.
    /// </summary>
    public LearningAnswers Learning => _learning.Value;
}
