namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculators say about things the default pack doesn't have, in a copy of it with rows added.
/// </summary>
public sealed class AlteredPackTests : IDisposable
{
    private static readonly DateTime _now = ReferenceCompanyOptions.DefaultMoment;

    private readonly string _folder = Directory.CreateTempSubdirectory("crestapps-pack-").FullName;

    public AlteredPackTests()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(ReferenceTables.PacksFolder, ReferenceCompanyOptions.DefaultPack)))
        {
            File.Copy(file, Path.Combine(_folder, Path.GetFileName(file)));
        }
    }

    [Theory]
    [InlineData("address-opt-outs", "extra,Phone,+15125550167,2026-11-01 09:00,")]
    [InlineData("do-not-call-list", "extra,+15125550167,")]
    [InlineData("contact-opt-outs", "extra,northwest-clinic-billing,Phone,2026-11-01 09:00,")]
    [InlineData("contact-opt-outs", null)]
    public void CallToAContact_IsAllowedUnlessTheNumberIsBlocked(string table, string row)
    {
        Add("activities", "extra,contacts:northwest-clinic-billing,Call,2026-12-01 09:00,2026-12-09 09:00,ruben-castillo,Normal,,,,");

        if (row is not null)
        {
            Add(table, row);
        }

        Assert.Equal(row is null, Answers.Crm.Planned.Single(activity => activity.Key == "extra").IsAllowed);
    }

    [Fact]
    public void LeadThatBecameAContact_CantBeReachedWhenTheContactOptedOut()
    {
        Assert.Contains("Phone", Answers.Crm.Leads["lead-mira-ibarra"].Channels);

        Add("contact-opt-outs", "extra,beacon-travel-billing,Phone,2026-11-01 09:00,");

        Assert.DoesNotContain("Phone", Answers.Crm.Leads["lead-mira-ibarra"].Channels);
    }

    [Fact]
    public void LeadsThatBecameOneContact_AreOnePerson()
    {
        Add("leads", CopyOf("leads", "lead-mira-ibarra", ("key", "extra"), ("phone", "+15125550167"), ("email", "extra@example.com")));
        Assert.Contains("Phone", Answers.Crm.Leads["extra"].Channels);

        Add("lead-opt-outs", "extra,lead-mira-ibarra,Phone,2026-11-01 09:00,");

        Assert.DoesNotContain("Phone", Answers.Crm.Leads["extra"].Channels);
    }

    [Fact]
    public void OpportunityWithoutAContact_HasNoNextStep()
    {
        Add("opportunities", CopyOf("opportunities", "opp-northside-chairs", ("key", "extra"), ("contact", "")));

        Assert.False(Answers.Crm.Opportunities["extra"].HasNextStep);
    }

    [Fact]
    public void WhatIsPlannedWithALead_IsANextStepWithTheContactItBecame()
    {
        Add("opportunities", CopyOf("opportunities", "opp-northside-chairs", ("key", "extra"), ("contact", "beacon-travel-billing")));
        Assert.False(Answers.Crm.Opportunities["extra"].HasNextStep);

        Add("activities", "extra,leads:lead-mira-ibarra,Call,2026-12-01 09:00,2026-12-09 09:00,ruben-castillo,Normal,,,,");
        Assert.True(Answers.Crm.Opportunities["extra"].HasNextStep);
    }

    [Fact]
    public void TicketClosedWithoutASolution_HasNoTargetLeft()
    {
        Add("ticket-events", "extra,tk-granite-desks,2026-12-07 08:30,Close,samir-patel,");

        Assert.All(Answers.Service.Tickets["tk-granite-desks"].Targets, target => Assert.Equal("Cancelled", target.State));
        Assert.Empty(Answers.Service.Tickets["tk-granite-desks"].MissedBefore(_now, _now.AddHours(8)));
    }

    [Fact]
    public void SolvedTicketPutOnHold_HasToBeSolvedAgain()
    {
        Add("ticket-events", "extra-1,tk-granite-desks,2026-12-07 08:20,Solve,samir-patel,");
        Add("ticket-events", "extra-2,tk-granite-desks,2026-12-07 08:30,Hold,samir-patel,");

        Assert.Equal("Running", Answers.Service.Tickets["tk-granite-desks"].Targets.Single(target => target.Metric == "Resolution").State);
    }

    [Fact]
    public void TargetMissedBeforeTheTicketWasClosed_IsStillMissed()
    {
        Assert.Contains(Answers.Service.Tickets["tk-copper-kettle-late"].Missed(_now), target => target.Metric == "FirstResponse");

        Add("ticket-events", "extra,tk-copper-kettle-late,2026-12-07 08:30,Close,samir-patel,");

        Assert.Contains(Answers.Service.Tickets["tk-copper-kettle-late"].Missed(_now), target => target.Metric == "FirstResponse");
    }

    [Fact]
    public void ReplyLongAfterTheSolution_CantBeOnTheSameTicket()
    {
        Add("ticket-events", "extra-1,tk-granite-desks,2026-12-07 08:20,Solve,samir-patel,");
        Add("ticket-events", "extra-2,tk-granite-desks,2026-12-14 08:30,Customer,samir-patel,");

        Assert.Throws<InvalidOperationException>(() => Answers.Service);
    }

    [Theory]
    [InlineData("2026-12-01 09:00", "", true)]
    [InlineData("", "", false)]
    [InlineData("2026-12-01 09:00", "2026-12-02 09:00", false)]
    public void Certificate_IsRenewedOnlyByOneThatCounts(string checkedAt, string revokedAt, bool renewed)
    {
        Add("certificates", $"extra,marisol-vega,first-aid,FA-1,2026-11-30,2028-11-29,2026-12-01 09:00,{checkedAt},{revokedAt},first-aid-marisol");

        Assert.Equal(renewed, Answers.Learning.Certificates["first-aid-marisol"].IsRenewed);
    }

    [Theory]
    [InlineData("2", "Overdue")]
    [InlineData("3", "Completed")]
    public void CourseWithEveryStepDone_IsCompleted(string steps, string state)
    {
        Add("learning-progress", $"extra,bella-tran,bank-details,2026-12-04 09:00,{steps}");

        Assert.Equal(state, Answers.Learning.Training.Single(training => training.Person == "bella-tran" && training.Requirement == "req-bank-details").State);
    }

    [Fact]
    public void ReturnThatMovesNoMoney_KeepsWhatItsUnitsCost()
    {
        var value = Answers.Sales.ReturnValues["r10"];

        Add("order-refunds", CopyOf("order-refunds", null, ("key", "extra"), ("order", "o10149"), ("refundedAt", "2026-12-01 09:00"), ("amount", "all"), ("restock", "no")));

        Assert.True(value > 0m);
        Assert.Equal(value, Answers.Sales.ReturnValues["r10"]);
    }

    public void Dispose()
        => Directory.Delete(_folder, recursive: true);

    private ReferenceAnswers Answers => new(ReferenceTables.Load(_folder));

    private void Add(string table, string row)
        => File.AppendAllText(Path.Combine(_folder, table + ".csv"), row + "\n");

    // A row like another one, or an empty one, with other values in some columns.
    private string CopyOf(string table, string key, params (string Column, string Value)[] values)
    {
        var rows = ReferenceTables.Load(_folder)[table];
        var row = key is null ? null : rows.Single(candidate => candidate.Key == key);

        return string.Join(',', rows[0].Values.Keys.Select(column => values.FirstOrDefault(value => value.Column == column).Value ?? row?.Values[column] ?? string.Empty));
    }
}
