using System.Globalization;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about invoices, payments, recurring billing and what may be chased.
/// </summary>
public sealed class MoneyAnswers
{
    /// <summary>
    /// What the key of an invoice for a late fee starts with. The key of the late invoice follows.
    /// </summary>
    public const string LateFeePrefix = "fee@";

    private readonly ReferenceTables _tables;
    private readonly MoneyRules _rules;
    private readonly DateTime _moment;
    private readonly DateOnly _today;
    private readonly Dictionary<string, Account> _accounts;
    private readonly Dictionary<string, Entry> _invoices = new(StringComparer.Ordinal);
    private readonly ILookup<string, (decimal Net, decimal Rate)> _lines;

    internal MoneyAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _moment = moment;
        _today = DateOnly.FromDateTime(moment);
        _rules = tables.ReadJson<MoneyRules>("money");
        _lines = tables["invoice-lines"].ToLookup(row => row["invoice"], ReadLine, StringComparer.Ordinal);
        _accounts = tables["accounts"].ToDictionary(row => row.Key, row => new Account(row["currency"]), StringComparer.Ordinal);

        foreach (var row in tables["account-terms"])
        {
            _accounts[row["account"]].RemindersPaused = row.Flag("remindersPaused");
            _accounts[row["account"]].LateFeesExempt = row.Flag("lateFeesExempt");
        }

        foreach (var row in tables["contact-opt-outs"])
        {
            _accounts[tables.Find("contacts", row["contact"])["account"]].ContactOptedOut = true;
        }

        ReadInvoices();
        ReadBilled();
        Replay();

        Invoices = _invoices.ToDictionary(entry => entry.Key, entry => Answer(entry.Key, entry.Value), StringComparer.Ordinal);
        Aging = [.. Invoices.Values.Where(invoice => invoice.Due > 0m).GroupBy(invoice => (invoice.Account, invoice.Currency)).Select(Age)];
        Credits = _accounts.Where(account => account.Value.Credit > 0m).ToDictionary(account => account.Key, account => account.Value.Credit, StringComparer.Ordinal);
        ExpectedInvoices = [.. ReadExpected().OrderBy(invoice => invoice.Date).ThenBy(invoice => invoice.Source, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Gets every invoice by its key, late fees included.
    /// </summary>
    public IReadOnlyDictionary<string, InvoiceAnswer> Invoices { get; }

    /// <summary>
    /// Gets what each account owes, by how late it is.
    /// </summary>
    public IReadOnlyList<AgingAnswer> Aging { get; }

    /// <summary>
    /// Gets the unused credit of the accounts that have some, by the account's key, in the account's currency.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> Credits { get; }

    /// <summary>
    /// Gets the invoices still to be made for November, by date.
    /// </summary>
    public IReadOnlyList<ExpectedInvoice> ExpectedInvoices { get; }

    private static (decimal Net, decimal Rate) ReadLine(ReferenceRow row)
    {
        var amount = Round(row.Number("quantity") * row.Number("unitPrice"));

        if (row.Values.ContainsKey("discountPercent") && row.NumberOrNull("discountPercent") is { } percent)
        {
            amount -= Round(amount * percent / 100m);
        }

        return (amount, row.NumberOrNull("taxPercent") ?? 0m);
    }

    // The tax is worked out per rate on the sum of the lines, not line by line.
    private static decimal Total(IEnumerable<(decimal Net, decimal Rate)> lines)
        => lines.GroupBy(line => line.Rate).Sum(group =>
        {
            var net = group.Sum(line => line.Net);

            return net + Round(net * group.Key / 100m);
        });

    private static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private void ReadInvoices()
    {
        foreach (var row in _tables["invoices"])
        {
            var issued = row.Time("issuedAt") is { } time ? DateOnly.FromDateTime(time) : (DateOnly?)null;
            var parts = (row["schedule"]?.Split(' ') ?? []).Select(part => part.Split(':')).Select(part => new Part(Day(part[0]), decimal.Parse(part[1], CultureInfo.InvariantCulture))).ToList();

            _invoices[row.Key] = new Entry(row["account"], Total(_lines[row.Key]))
            {
                Status = row["status"],
                IssuedOn = issued,
                DueOn = parts.Count > 0 ? parts[^1].DueOn : DueDate(issued, row["term"]),
                Parts = parts,
                RemindersPaused = row.Flag("remindersPaused"),
                LateFeesExempt = row.Flag("lateFeesExempt"),
                Disputed = row.Flag("disputed"),
            };
        }

        foreach (var note in _tables["credit-notes"].Where(row => row["status"] == "Draft"))
        {
            _invoices[note["invoice"]].DraftedCredit = CreditTotal(note);
        }
    }

    private DateOnly? DueDate(DateOnly? issued, string term)
        => issued?.AddDays(_tables.Find("payment-terms", term).Integer("days"));

    private static DateOnly Day(string value)
        => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    // What the recurring plans and the agreements billed while the billing ran by itself.
    private void ReadBilled()
    {
        foreach (var plan in _tables["recurring-plans"].Where(row => row["status"] != "Draft"))
        {
            var last = Min(plan.Time("stoppedAt") is { } stopped ? DateOnly.FromDateTime(stopped) : _rules.BilledThrough, _rules.BilledThrough);

            foreach (var (day, total) in RecurringPlans.Runs(_tables, plan, last))
            {
                AddBilled(plan.Key, plan["account"], day, total, plan["term"], drafted: plan["mode"] == "Draft");
            }
        }

        foreach (var agreement in _tables["agreements"])
        {
            var last = Min(agreement.Time("suspendedAt") is { } suspended ? DateOnly.FromDateTime(suspended) : _rules.BilledThrough, _rules.BilledThrough);

            foreach (var (day, total) in AgreementBilling.Periods(_tables, agreement, last))
            {
                AddBilled(agreement.Key, agreement["account"], day, total, _rules.AgreementTerm, drafted: false);
            }
        }
    }

    // A plan that only drafts, or a total a second person has to approve, leaves an invoice that isn't issued.
    private void AddBilled(string source, string account, DateOnly day, decimal total, string term, bool drafted)
    {
        var status = drafted ? "Draft" : total >= _rules.ApprovalThreshold ? "PendingApproval" : "Open";

        _invoices[$"{source}@{day:yyyy-MM-dd}"] = status == "Open"
            ? new Entry(account, total) { Status = status, IssuedOn = day, DueOn = DueDate(day, term) }
            : new Entry(account, total) { Status = status };
    }

    private IEnumerable<ExpectedInvoice> ReadExpected()
    {
        // To the end of the month after, also when the month before it is shorter.
        var from = _rules.BilledThrough.AddDays(1);
        var to = from.AddMonths(1).AddDays(-1);

        foreach (var plan in _tables["recurring-plans"].Where(row => row["status"] == "Active"))
        {
            foreach (var (day, total) in RecurringPlans.Runs(_tables, plan, to).Where(run => run.Day >= from))
            {
                yield return Expect(plan, day, total, needsApproval: plan["mode"] != "Draft");
            }
        }

        foreach (var agreement in _tables["agreements"].Where(row => row["status"] == "Active"))
        {
            foreach (var (day, total) in AgreementBilling.Periods(_tables, agreement, to).Where(period => period.Day >= from))
            {
                yield return Expect(agreement, day, total, needsApproval: true);
            }
        }

        // A plan that only drafts leaves the limit to whoever issues the draft.
        ExpectedInvoice Expect(ReferenceRow source, DateOnly day, decimal total, bool needsApproval)
            => new(source.Key, source["account"], _accounts[source["account"]].Currency, day, total, needsApproval && total >= _rules.ApprovalThreshold);
    }

    // Plays what moved money in the order it happened. A stable sort: what happened at the same minute stays in the order of
    // the tables.
    private void Replay()
    {
        var events = new List<(DateTime Time, Action Apply)>();

        foreach (var row in _tables["payments"])
        {
            events.Add((row.Time("receivedAt").Value, () => Pay(row)));
        }

        foreach (var row in _tables["credit-notes"].Where(row => row["status"] == "Issued"))
        {
            events.Add((row.Time("at").Value, () => Credit(row)));
        }

        foreach (var row in _tables["late-fee-policies"])
        {
            events.Add((row.Time("assessedAt").Value, () => ChargeLateFees(row)));
        }

        foreach (var (_, apply) in events.Where(entry => entry.Time <= _moment).OrderBy(entry => entry.Time))
        {
            apply();
        }
    }

    private void Pay(ReferenceRow row)
    {
        var invoice = _invoices[row["invoice"]];
        var part = row["part"] is null ? null : invoice.Parts[row.Integer("part") - 1];
        var amount = row["amount"] != "all" ? row.Number("amount") : part is null ? invoice.Due : part.Amount - part.Paid;

        invoice.Paid += amount;

        if (part is not null)
        {
            part.Paid += amount;

            return;
        }

        // A payment that names no part pays the earliest ones first.
        foreach (var open in invoice.Parts)
        {
            var share = Math.Min(amount, open.Amount - open.Paid);

            open.Paid += share;
            amount -= share;
        }
    }

    private decimal CreditTotal(ReferenceRow note)
        => Total(_tables["credit-note-lines"].Where(line => line["creditNote"] == note.Key).Select(line => (line.Number("net"), _tables.Find("invoice-lines", line["invoiceLine"]).NumberOrNull("taxPercent") ?? 0m)));

    private void Credit(ReferenceRow note)
    {
        var invoice = _invoices[note["invoice"]];
        var total = CreditTotal(note);

        switch (note["disposition"])
        {
            case "ReduceBalance":
                invoice.Credited += total;
                break;

            case "CustomerCredit":
                invoice.GivenBack += total;
                _accounts[invoice.Account].Credit += total;
                break;

            case "RefundedElsewhere":
                invoice.GivenBack += total;
                break;
        }
    }

    private void ChargeLateFees(ReferenceRow policy)
    {
        var day = DateOnly.FromDateTime(policy.Time("assessedAt").Value);

        foreach (var (key, invoice) in _invoices.ToList())
        {
            if (invoice.Due > 0m &&
                invoice.Due >= policy.Number("minimumBalance") &&
                day.DayNumber - invoice.DueOn.Value.DayNumber > policy.Integer("graceDays") &&
                !invoice.LateFeesExempt &&
                !_accounts[invoice.Account].LateFeesExempt)
            {
                _invoices[LateFeePrefix + key] = new Entry(invoice.Account, Math.Min(Round(invoice.Due * policy.Number("percent") / 100m), policy.Number("cap"))) { Status = "Open", IssuedOn = day, DueOn = day };
            }
        }
    }

    private InvoiceAnswer Answer(string key, Entry invoice)
    {
        var account = _accounts[invoice.Account];
        var lateParts = invoice.Parts.Count > 0
            ? invoice.Parts.Select(part => (Days: _today.DayNumber - part.DueOn.DayNumber, Due: part.Amount - part.Paid))
            : [(Days: _today.DayNumber - (invoice.DueOn ?? _today).DayNumber, invoice.Due)];
        var late = lateParts.Where(part => part.Days > 0 && part.Due > 0m).ToList();

        // A credit note takes off the whole invoice, not one part, so the late parts can add up to more than is still owed.
        var lateAmount = Math.Min(late.Sum(part => part.Due), Math.Max(0m, invoice.Due));

        return new InvoiceAnswer(key, invoice.Account, account.Currency, invoice.Status, invoice.Total, invoice.IssuedOn, invoice.DueOn, invoice.Paid, invoice.Credited, invoice.GivenBack, invoice.Due, lateAmount, OwedParts(invoice), [.. Blocks()]);

        IEnumerable<ChaseBlock> Blocks()
        {
            switch (invoice.Status)
            {
                case "Draft":
                case "PendingApproval":
                    yield return ChaseBlock.NotIssued;
                    yield break;

                case "Void":
                    yield return ChaseBlock.Void;
                    yield break;

                case "WrittenOff":
                    yield return ChaseBlock.WrittenOff;
                    yield break;
            }

            if (invoice.Due <= 0m)
            {
                yield return ChaseBlock.Settled;
                yield break;
            }

            if (late.Count == 0)
            {
                yield return ChaseBlock.NotLate;
            }
            else if (late.Max(part => part.Days) < _rules.ChaseAfterDaysLate)
            {
                yield return ChaseBlock.TooSoon;
            }

            if (invoice.Disputed)
            {
                yield return ChaseBlock.Disputed;
            }

            if (invoice.RemindersPaused)
            {
                yield return ChaseBlock.InvoicePaused;
            }

            if (account.RemindersPaused)
            {
                yield return ChaseBlock.AccountPaused;
            }

            if (account.ContactOptedOut)
            {
                yield return ChaseBlock.ContactOptedOut;
            }

            if (account.Credit >= invoice.Due)
            {
                yield return ChaseBlock.CoveredByCredit;
            }

            if (invoice.DraftedCredit >= invoice.Due)
            {
                yield return ChaseBlock.CreditNoteDrafted;
            }
        }
    }

    // A credit note takes off the whole invoice, not one part: it pays the earliest ones, so the last parts are still owed.
    private static List<(DateOnly DueOn, decimal Amount)> OwedParts(Entry invoice)
    {
        var owed = new List<(DateOnly DueOn, decimal Amount)>();
        var left = Math.Max(0m, invoice.Due);

        if (invoice.DueOn is null || invoice.Parts.Count == 0)
        {
            return invoice.DueOn is { } dueOn && left > 0m ? [(dueOn, left)] : owed;
        }

        foreach (var part in invoice.Parts.OrderByDescending(part => part.DueOn))
        {
            var amount = Math.Min(left, part.Amount - part.Paid);

            if (amount > 0m)
            {
                owed.Add((part.DueOn, amount));
                left -= amount;
            }
        }

        return owed;
    }

    // By the day what is owed is due on, which for an invoice paid in parts is the day of each part that is left.
    private AgingAnswer Age(IGrouping<(string Account, string Currency), InvoiceAnswer> invoices)
    {
        return new AgingAnswer(invoices.Key.Account, invoices.Key.Currency, Sum(int.MinValue, 0), Sum(1, 30), Sum(31, 60), Sum(61, 90), Sum(91, int.MaxValue), invoices.Count());

        decimal Sum(int from, int to)
            => invoices.SelectMany(invoice => invoice.OwedParts).Where(part => _today.DayNumber - part.DueOn.DayNumber is var late && late >= from && late <= to).Sum(part => part.Amount);
    }

    private static DateOnly Min(DateOnly first, DateOnly second)
        => first < second ? first : second;

    private sealed class Account
    {
        public Account(string currency)
        {
            Currency = currency;
        }

        public string Currency { get; }

        public decimal Credit { get; set; }

        public bool RemindersPaused { get; set; }

        public bool LateFeesExempt { get; set; }

        public bool ContactOptedOut { get; set; }
    }

    private sealed class Part
    {
        public Part(DateOnly dueOn, decimal amount)
        {
            DueOn = dueOn;
            Amount = amount;
        }

        public DateOnly DueOn { get; }

        public decimal Amount { get; }

        public decimal Paid { get; set; }
    }

    private sealed class Entry
    {
        public Entry(string account, decimal total)
        {
            Account = account;
            Total = total;
        }

        public string Account { get; }

        public decimal Total { get; }

        public string Status { get; init; }

        public DateOnly? IssuedOn { get; init; }

        public DateOnly? DueOn { get; init; }

        public List<Part> Parts { get; init; } = [];

        public bool RemindersPaused { get; init; }

        public bool LateFeesExempt { get; init; }

        public bool Disputed { get; init; }

        public decimal Paid { get; set; }

        public decimal Credited { get; set; }

        public decimal GivenBack { get; set; }

        public decimal DraftedCredit { get; set; }

        public decimal Due => Status == "Open" ? Total - Paid - Credited : 0m;
    }
}
