using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The coverage card's pickers: the work roles, time stages, sites and subject values chosen in a list post one value
/// each, an older text box posts them comma-separated, and both give the same rule; a folded row opens again only when
/// the page comes back with something typed in it or an error; each row, saved or the repeater's template, is drawn
/// with its fields named under its key.
/// </summary>
public sealed class AgreementCoverageEditorTests
{
    [Fact]
    public void ValuesPickedInAList_AndTypedWithCommas_GiveTheSameRule()
    {
        // Arrange
        var picked = new CoverageRuleRowViewModel
        {
            Include = true,
            WorkRoles = ["engineer", "lead"],
            Stages = ["billable"],
            Sites = ["site-1"],
            Subjects = [new CoverageSubjectRowViewModel { Kind = "Desk", Values = ["desk-a", "desk-b"] }],
            ScheduleId = " hours-1 ",
            Inside = false,
            RateCardId = "card-1",
        };
        var typed = new CoverageRuleRowViewModel
        {
            Include = true,
            WorkRoles = ["engineer, lead"],
            Stages = ["billable"],
            Sites = ["site-1"],
            Subjects = [new CoverageSubjectRowViewModel { Kind = "Desk", Values = ["desk-a; desk-b"] }],
            ScheduleId = "hours-1",
            Inside = false,
            RateCardId = "card-1",
        };

        // Act
        var fromPicker = AgreementCoverageDisplayDriver.ToRule(picked);
        var fromText = AgreementCoverageDisplayDriver.ToRule(typed);

        // Assert
        foreach (var rule in new[] { fromPicker, fromText })
        {
            Assert.Equal(["engineer", "lead"], rule.WorkRoleIds);
            Assert.Equal(["billable"], rule.TimeStageIds);
            Assert.Equal(["site-1"], rule.SiteIds);
            var filter = Assert.Single(rule.SubjectFilters);
            Assert.Equal("Desk", filter.Kind);
            Assert.Equal(["desk-a", "desk-b"], filter.Values);
            Assert.Equal("hours-1", rule.TimeWindow.HoursScheduleId);
            Assert.False(rule.TimeWindow.Inside);
            Assert.Equal("card-1", rule.RateCardId);
        }
    }

    [Fact]
    public void ARule_ComesBackToTheEditorWithItsValues()
    {
        // Arrange
        var rule = new CoverageRule
        {
            Include = false,
            WorkRoleIds = ["engineer"],
            SubjectFilters = [new CoverageSubjectFilter { Kind = "Desk", Values = ["desk-a"] }, new CoverageSubjectFilter { Kind = "desk", Values = ["desk-b"] }],
            RateCardId = "card-1",
        };

        // Act
        var row = AgreementCoverageDisplayDriver.ToRow(rule);

        // Assert
        Assert.False(row.Include);
        Assert.Equal(["engineer"], row.WorkRoles);
        var subject = Assert.Single(row.Subjects);
        Assert.Equal(["desk-a", "desk-b"], subject.Values);
        Assert.Equal("card-1", row.RateCardId);
        Assert.False(AgreementCoverageDisplayDriver.IsEmpty(row));
    }

    [Fact]
    public void ARowWithNothingChosen_IsEmpty()
    {
        // Arrange
        var row = new CoverageRuleRowViewModel
        {
            WorkRoles = [""],
            Subjects = [new CoverageSubjectRowViewModel { Kind = "Desk", Values = [" "] }],
        };

        // Act & Assert
        Assert.True(AgreementCoverageDisplayDriver.IsEmpty(row));
    }

    [Fact]
    public async Task ASaveWithAFiltersFeatureOff_KeepsTheFilter()
    {
        // Arrange: a rule for two desks, a catch-all after it, and Tickets, which registers the desks, turned off.
        var agreement = new Agreement
        {
            CoverageRules =
            [
                new CoverageRule { Include = true, SubjectFilters = [new CoverageSubjectFilter { Kind = "Desk", Values = ["desk-a", "desk-b"] }] },
                new CoverageRule { Include = false },
            ],
        };
        var driver = new AgreementCoverageDisplayDriver(
            [],
            new AgreementCoverageFilterNames(RecipeRoundTrip.Localizer<AgreementCoverageFilterNames>()),
            new AgreementCoverageChoices(new ServiceCollection().BuildServiceProvider(), null),
            new AgreementEntitlementsStepTests.InMemoryShapeState(),
            RecipeRoundTrip.Localizer<AgreementCoverageDisplayDriver>());

        // Act: the page shows the rule without its desks, and a rule is added above it.
        await ((IDisplayDriver<Agreement>)driver).UpdateEditorAsync(agreement, BoundFormUpdateModel.CreateContext(
            ("AgreementCoverage.Rows.Index", "k1"),
            ("AgreementCoverage.Rows[k1].IsNew", "true"),
            ("AgreementCoverage.Rows[k1].Include", "true"),
            ("AgreementCoverage.Rows[k1].Sites", "site-1"),
            ("AgreementCoverage.Rows.Index", "0"),
            ("AgreementCoverage.Rows[0].IsNew", "false"),
            ("AgreementCoverage.Rows[0].Position", "0"),
            ("AgreementCoverage.Rows[0].Include", "true"),
            ("AgreementCoverage.Rows[0].Subjects[0].Kind", "RecordKind"),
            ("AgreementCoverage.Rows[0].Subjects[0].Values", "Ticket")));

        // Assert
        Assert.Equal(2, agreement.CoverageRules.Count);
        Assert.Empty(agreement.CoverageRules[0].SubjectFilters);
        Assert.Equal(["Desk=desk-a,desk-b", "RecordKind=Ticket"], agreement.CoverageRules[1].SubjectFilters.Select(filter => filter.Kind + "=" + string.Join(',', filter.Values)));
    }

    [Fact]
    public void AFoldedNewRow_OpensWhenTheRefusedPageHasSomethingTypedInIt()
    {
        // Arrange
        var typed = new ModelStateDictionary();
        typed.SetModelValue("Agreement.NewRow.Amount", "10", "10");
        typed.SetModelValue("Agreement.NewRow.Billable", "false", "false");
        typed.AddModelError("Agreement.Name", "Required.");

        var untouched = new ModelStateDictionary();
        untouched.SetModelValue("Agreement.NewRow.Amount", string.Empty, string.Empty);
        untouched.SetModelValue("Agreement.NewRow.Billable", "false", "false");
        untouched.AddModelError("Agreement.Name", "Required.");

        var saved = new ModelStateDictionary();
        saved.SetModelValue("Agreement.NewRow.Amount", "10", "10");
        saved.MarkFieldValid("Agreement.NewRow.Amount");

        // Act & Assert
        Assert.True(AgreementEditorSections.IsOpen(typed, "Agreement.NewRow", "Amount", "Billable"));
        Assert.False(AgreementEditorSections.IsOpen(untouched, "Agreement.NewRow", "Amount", "Billable"));
        Assert.False(AgreementEditorSections.IsOpen(saved, "Agreement.NewRow", "Amount"));
    }

    [Fact]
    public void AFoldedExistingRow_OpensOnlyOnItsOwnError()
    {
        // Arrange
        var state = new ModelStateDictionary();
        state.SetModelValue("Agreement.Rows[0].Amount", "10", "10");
        state.AddModelError("Agreement.Rows[1].Amount", "Too large.");

        // Act & Assert
        Assert.False(AgreementEditorSections.IsOpen(state, "Agreement.Rows[0]"));
        Assert.True(AgreementEditorSections.IsOpen(state, "Agreement.Rows[1]"));
    }

    [Fact]
    public void ARowsViewData_NamesItsFieldsUnderItsKey_AndCarriesTheCard()
    {
        // Arrange
        var parent = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary());
        parent.TemplateInfo.HtmlFieldPrefix = "AgreementCoverage";
        var card = new AgreementCoverageViewModel();
        var row = new CoverageRuleRowViewModel { IsNew = true };

        // Act
        var saved = AgreementRepeaterRows.For(parent, card, "AgreementCoverage.Rows", "2", row, 3);
        var template = AgreementRepeaterRows.For(parent, card, "AgreementCoverage.Rows", AgreementRepeaterRows.TemplateKey, row, 0);

        // Assert
        Assert.Equal("AgreementCoverage.Rows[2]", saved.TemplateInfo.HtmlFieldPrefix);
        Assert.Equal("AgreementCoverage.Rows[__KEY__]", template.TemplateInfo.HtmlFieldPrefix);
        Assert.Same(row, saved.Model);
        Assert.Same(card, saved[AgreementRepeaterRows.EditorKey]);
        Assert.Equal(("AgreementCoverage.Rows", "2", 3), ((string)saved[AgreementRepeaterRows.ListNameKey], (string)saved[AgreementRepeaterRows.RowKeyKey], (int)saved[AgreementRepeaterRows.NumberKey]));
        Assert.Equal("AgreementCoverage", parent.TemplateInfo.HtmlFieldPrefix);
    }
}
