using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.WorkOrders.Controllers;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using CrestApps.OrchardCore.WorkOrders.ViewModels;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// The Work Order Settings type, checklist and sub-status editors fill and save their records through
/// <see cref="WorkOrderSettingsEditorRules"/>. These tests pin what the editors did before the rules moved there: what
/// a saved record holds, which errors a post gets and on which field, and what an editor shows for a record.
/// </summary>
public sealed class WorkOrderSettingsEditorRulesTests
{
    private static readonly PassThroughStringLocalizer<WorkOrderSettingsController> _s = new();

    /// <summary>
    /// A saved type gets the posted fields tidied: trimmed texts, the currency in upper case, lists without blanks or
    /// repeats, lines with text only, skills in range and counts never negative.
    /// </summary>
    [Fact]
    public void ApplyType_SavesTheTidiedFields()
    {
        // Arrange
        var item = new WorkOrderType();
        var form = new WorkOrderTypeEditViewModel
        {
            Name = "  Boiler service  ",
            Color = "  ",
            DefaultDurationMinutes = 90,
            CrewSize = 2,
            DefaultPriority = WorkOrderPriority.High,
            ServiceLevelPolicyId = string.Empty,
            BillingMode = WorkOrderBillingMode.TimeAndMaterials,
            Currency = " eur ",
            FixedPrice = 150m,
            RequiresSignature = true,
            RequiredPhotos = -2,
            ChecklistTemplateIds = ["checklist-1", "", "checklist-1", "checklist-2"],
            RequiredSkills =
            [
                new SkillRequirement { SkillId = "gas", MinProficiency = 9 },
                new SkillRequirement { SkillId = "gas", MinProficiency = 2 },
                new SkillRequirement { SkillId = "", MinProficiency = 3 },
                new SkillRequirement { SkillId = "electrical", MinProficiency = 0 },
            ],
            RequiredCertificationIds = ["cert-1", "cert-1", null],
            AppointmentTypeIds = ["visit", "", "visit"],
            Lines =
            [
                new LineEditModel { Id = "line-1", Kind = WorkOrderLineKind.Product, Description = "  Filter  ", StockItemId = "stock-1", Quantity = -1, UnitPrice = -5, Billable = false },
                new LineEditModel { Kind = WorkOrderLineKind.Labor, Description = "Labour", StockItemId = "stock-2", Quantity = 2, UnitPrice = 80 },
                new LineEditModel { Description = "   " },
            ],
        };

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyType(item, form, _s);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Boiler service", item.Name);
        Assert.Null(item.Color);
        Assert.Equal((90, 2, WorkOrderPriority.High), (item.DefaultDurationMinutes, item.CrewSize, item.DefaultPriority));
        Assert.Null(item.ServiceLevelPolicyId);
        Assert.Equal("EUR", item.Currency);
        Assert.Null(item.FixedPrice);
        Assert.True(item.RequiresSignature);
        Assert.Equal(0, item.RequiredPhotos);
        Assert.Equal(["checklist-1", "checklist-2"], item.ChecklistTemplateIds);
        Assert.Equal([("gas", 5), ("electrical", 1)], item.RequiredSkills.Select(skill => (skill.SkillId, skill.MinProficiency)));
        Assert.Equal(["cert-1"], item.RequiredCertificationIds);
        Assert.Equal(["visit"], item.AppointmentTypeIds);
        Assert.Collection(
            item.DefaultLines,
            line =>
            {
                Assert.Equal(("line-1", WorkOrderLineKind.Product, "Filter", "stock-1"), (line.Id, line.Kind, line.Description, line.StockItemId));
                Assert.Equal((0m, 0m, false), (line.QuantityEstimated, line.UnitPrice, line.Billable));
            },
            line =>
            {
                Assert.Null(line.Id);
                Assert.Null(line.StockItemId);
                Assert.Equal((2m, 80m), (line.QuantityEstimated, line.UnitPrice));
            });
    }

    /// <summary>
    /// A type with no currency is in US dollars.
    /// </summary>
    [Fact]
    public void ApplyType_WithoutACurrency_UsesUsDollars()
    {
        // Arrange
        var item = new WorkOrderType();

        // Act
        WorkOrderSettingsEditorRules.ApplyType(item, new WorkOrderTypeEditViewModel { Name = "Repair", Currency = " " }, _s);

        // Assert
        Assert.Equal("USD", item.Currency);
    }

    /// <summary>
    /// A fixed-price type without a price above zero is refused on the price field; the fields are still applied, as
    /// they were, so the editor shows what was typed.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-10)]
    public void ApplyType_AFixedPriceWithoutAPrice_IsRefusedOnThePriceField(int? price)
    {
        // Arrange
        var item = new WorkOrderType();
        var form = new WorkOrderTypeEditViewModel { Name = "Repair", BillingMode = WorkOrderBillingMode.FixedPrice, FixedPrice = price };

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyType(item, form, _s);

        // Assert
        var error = Assert.Single(errors);
        Assert.Equal(nameof(WorkOrderTypeEditViewModel.FixedPrice), error.Field);
        Assert.Equal("Enter the fixed price.", error.Message);
        Assert.Equal("Repair", item.Name);
        Assert.Equal(WorkOrderBillingMode.FixedPrice, item.BillingMode);
    }

    /// <summary>
    /// A fixed-price type keeps its price.
    /// </summary>
    [Fact]
    public void ApplyType_AFixedPriceWithAPrice_KeepsIt()
    {
        // Arrange
        var item = new WorkOrderType();

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyType(item, new WorkOrderTypeEditViewModel { Name = "Repair", BillingMode = WorkOrderBillingMode.FixedPrice, FixedPrice = 120m }, _s);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(120m, item.FixedPrice);
    }

    /// <summary>
    /// The type editor shows what the type holds.
    /// </summary>
    [Fact]
    public void FillType_ShowsTheType()
    {
        // Arrange
        var item = new WorkOrderType
        {
            Name = "Repair",
            Currency = "CAD",
            ChecklistTemplateIds = ["checklist-1"],
            RequiredSkills = [new SkillRequirement { SkillId = "gas", MinProficiency = 3 }],
            DefaultLines = [new WorkOrderLine { Id = "line-1", Kind = WorkOrderLineKind.Service, Description = "Visit", QuantityEstimated = 1, UnitPrice = 90 }],
        };

        // Act
        var model = WorkOrderSettingsEditorRules.FillType(item, "type-1");

        // Assert
        Assert.Equal(("type-1", "Repair", "CAD"), (model.Id, model.Name, model.Currency));
        Assert.Equal(["checklist-1"], model.ChecklistTemplateIds);
        Assert.Equal([("gas", 3)], model.RequiredSkills.Select(skill => (skill.SkillId, skill.MinProficiency)));
        Assert.Equal([("line-1", "Visit", 1m, 90m)], model.Lines.Select(line => (line.Id, line.Description, line.Quantity, line.UnitPrice)));
    }

    /// <summary>
    /// A saved checklist keeps the questions with text, each with only the limits its kind uses, and a question shown
    /// after a saved one keeps that condition.
    /// </summary>
    [Fact]
    public void ApplyChecklist_SavesTheQuestionsWithText_AndTheLimitsTheirKindUses()
    {
        // Arrange
        var item = new ChecklistTemplate { Questions = [new ChecklistQuestion { Id = "q1", Text = "Gas on?" }] };
        var form = new ChecklistTemplateEditViewModel
        {
            Name = "  Boiler  ",
            Questions =
            [
                new QuestionEditModel { Id = "q1", Section = "  Safety ", Text = " Gas on? ", Kind = ChecklistQuestionKind.Choice, Choices = "Yes\n No \nyes\n\nNo", Min = 1, Unit = "kg", Help = "  " },
                new QuestionEditModel { Text = "Pressure", Kind = ChecklistQuestionKind.Number, Min = 1, Max = 3, Unit = " bar ", Choices = "A" },
                new QuestionEditModel { Text = "Meter", Kind = ChecklistQuestionKind.MeterReading, Unit = " m3 ", ShowWhenQuestionId = "q1", ShowWhenEquals = " Yes " },
                new QuestionEditModel { Text = "   " },
            ],
        };

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyChecklist(item, form, _s);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Boiler", item.Name);
        Assert.Equal(3, item.Questions.Count);

        var choice = item.Questions[0];
        Assert.Equal(("q1", "Safety", "Gas on?", null), (choice.Id, choice.Section, choice.Text, choice.Help));
        Assert.Equal(["Yes", "No"], choice.Choices);
        Assert.Null(choice.Min);
        Assert.Null(choice.Unit);

        var number = item.Questions[1];
        Assert.False(string.IsNullOrEmpty(number.Id));
        Assert.Empty(number.Choices);
        Assert.Equal((1m, 3m, "bar", null), (number.Min, number.Max, number.Unit, number.Meter));

        var meter = item.Questions[2];
        Assert.Equal((null, "m3"), (meter.Unit, meter.Meter));
        var condition = Assert.Single(meter.Rule.Conditions);
        Assert.Equal(("q1", ConditionOperator.Is), (condition.Source, condition.Operator));
        Assert.Equal(["Yes"], condition.Values);
    }

    /// <summary>
    /// A question can depend only on a saved question with an answer given; otherwise it has no condition.
    /// </summary>
    [Fact]
    public void ApplyChecklist_KeepsNoConditionOnAnUnsavedQuestionOrWithoutAnAnswer()
    {
        // Arrange
        var item = new ChecklistTemplate { Questions = [new ChecklistQuestion { Id = "q1", Text = "Gas on?" }] };
        var form = new ChecklistTemplateEditViewModel
        {
            Name = "Boiler",
            Questions =
            [
                new QuestionEditModel { Id = "q1", Text = "Gas on?", ShowWhenQuestionId = "q1", ShowWhenEquals = "Yes" },
                new QuestionEditModel { Id = "q2", Text = "Pressure", ShowWhenQuestionId = "new-question", ShowWhenEquals = "Yes" },
                new QuestionEditModel { Id = "q3", Text = "Meter", ShowWhenQuestionId = "q1", ShowWhenEquals = " " },
            ],
        };

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyChecklist(item, form, _s);

        // Assert
        Assert.Empty(errors);
        Assert.All(item.Questions, question => Assert.Null(question.Rule));
    }

    /// <summary>
    /// A question that depends on one asked after it is refused for the whole form, naming the question.
    /// </summary>
    [Fact]
    public void ApplyChecklist_AQuestionThatDependsOnALaterOne_IsRefused()
    {
        // Arrange
        var item = new ChecklistTemplate
        {
            Questions = [new ChecklistQuestion { Id = "q1", Text = "Gas on?" }, new ChecklistQuestion { Id = "q2", Text = "Pressure" }],
        };
        var form = new ChecklistTemplateEditViewModel
        {
            Name = "Boiler",
            Questions =
            [
                new QuestionEditModel { Id = "q2", Text = "Pressure", ShowWhenQuestionId = "q1", ShowWhenEquals = "Yes" },
                new QuestionEditModel { Id = "q1", Text = "Gas on?" },
            ],
        };

        // Act
        var errors = WorkOrderSettingsEditorRules.ApplyChecklist(item, form, _s);

        // Assert
        var error = Assert.Single(errors);
        Assert.Equal(string.Empty, error.Field);
        Assert.Equal("\"Pressure\" can only depend on a question asked before it.", error.Message);
    }

    /// <summary>
    /// The checklist editor shows a meter question's meter as its unit and a question's condition.
    /// </summary>
    [Fact]
    public void FillChecklist_ShowsTheMeterAsTheUnit_AndTheCondition()
    {
        // Arrange
        var item = new ChecklistTemplate
        {
            Name = "Boiler",
            Questions =
            [
                new ChecklistQuestion { Id = "q1", Text = "Gas on?", Kind = ChecklistQuestionKind.Choice, Choices = ["Yes", "No"] },
                new ChecklistQuestion
                {
                    Id = "q2",
                    Text = "Meter",
                    Kind = ChecklistQuestionKind.MeterReading,
                    Meter = "m3",
                    Rule = new ConditionRule { Conditions = [new Condition { Source = "q1", Operator = ConditionOperator.Is, Values = ["Yes"] }] },
                },
            ],
        };

        // Act
        var model = WorkOrderSettingsEditorRules.FillChecklist(item, "checklist-1");

        // Assert
        Assert.Equal(("checklist-1", "Boiler"), (model.Id, model.Name));
        Assert.Equal("Yes\nNo", model.Questions[0].Choices);
        Assert.Equal(("m3", "q1", "Yes"), (model.Questions[1].Unit, model.Questions[1].ShowWhenQuestionId, model.Questions[1].ShowWhenEquals));
    }

    /// <summary>
    /// A saved sub-status gets the trimmed name, no color when blank, its parent status and whether it pauses the SLA.
    /// </summary>
    [Fact]
    public void ApplySubStatus_SavesTheTidiedFields()
    {
        // Arrange
        var item = new WorkOrderSubStatus { Color = "#ff0000" };

        // Act
        WorkOrderSettingsEditorRules.ApplySubStatus(item, new WorkOrderSubStatusEditViewModel { Name = " Waiting for parts ", ParentStatus = WorkOrderStatus.OnHold, Color = " ", PausesSla = true });

        // Assert
        Assert.Equal(("Waiting for parts", WorkOrderStatus.OnHold, null, true), (item.Name, item.ParentStatus, item.Color, item.PausesSla));
    }

    /// <summary>
    /// A new sub-status goes under On hold; an existing one shows its own parent status.
    /// </summary>
    [Fact]
    public void FillSubStatus_PutsANewOneUnderOnHold()
    {
        // Arrange
        var item = new WorkOrderSubStatus { Name = "Travelling", ParentStatus = WorkOrderStatus.InProgress };

        // Act
        var added = WorkOrderSettingsEditorRules.FillSubStatus(new WorkOrderSubStatus { ParentStatus = WorkOrderStatus.InProgress }, null);
        var existing = WorkOrderSettingsEditorRules.FillSubStatus(item, "sub-1");

        // Assert
        Assert.Equal(WorkOrderStatus.OnHold, added.ParentStatus);
        Assert.Equal(WorkOrderStatus.InProgress, existing.ParentStatus);
        Assert.Equal(("sub-1", "Travelling"), (existing.Id, existing.Name));
    }
}
