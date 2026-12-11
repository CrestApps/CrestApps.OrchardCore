using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Surveys.Core.Banks;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// How question banks and survey templates are listed, read, saved and deleted by the generic record tools: through the
/// services their admin pages use, so a bank's questions go with it when it is deleted and a template is checked by the
/// template editor's rules.
/// </summary>
internal static class SurveyRecordKinds
{
    /// <summary>
    /// The allow-listed fields of a question bank.
    /// </summary>
    /// <param name="bank">The bank.</param>
    /// <returns>The fields.</returns>
    public static object DescribeBank(QuestionBank bank)
        => new
        {
            id = bank.ItemId,
            name = bank.Name,
            title = bank.Title,
            description = bank.Description,
            tags = bank.Tags ?? [],
        };

    /// <summary>
    /// The allow-listed fields of a survey template; its questions are counted, not returned.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <returns>The fields.</returns>
    public static object DescribeTemplate(SurveyTemplate template)
        => new
        {
            id = template.ItemId,
            name = template.Name,
            title = template.Title,
            description = template.Description,
            kind = template.Kind,
            icon = template.Icon,
            position = template.Position,
            pages = template.Definition?.Pages?.Count ?? 0,
            questions = template.Definition?.Pages?.Sum(page => page.Questions?.Count ?? 0) ?? 0,
        };

    /// <summary>
    /// Finds a bank by its id.
    /// </summary>
    public static async ValueTask<QuestionBank> FindBankAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
        => await services.GetRequiredService<QuestionBankStore>().FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Lists banks as the banks page does: the text matches the title or name.
    /// </summary>
    public static async ValueTask<PageResult<QuestionBank>> ListBanksAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query?.Page ?? 1);
        var pageSize = Math.Max(1, query?.PageSize ?? 20);
        var (count, items) = await services.GetRequiredService<IQuestionBankQueries>().ListBanksAsync(query?.Text, (page - 1) * pageSize, pageSize, cancellationToken);

        return new PageResult<QuestionBank>
        {
            Count = count,
            Entries = [.. items],
        };
    }

    /// <summary>
    /// Makes a new bank.
    /// </summary>
    public static async ValueTask<QuestionBank> NewBankAsync(IServiceProvider services, CancellationToken cancellationToken)
        => await services.GetRequiredService<IQuestionBankManager>().NewBankAsync(cancellationToken);

    /// <summary>
    /// Checks a bank as a save of its form does.
    /// </summary>
    public static async ValueTask<ValidationResultDetails> ValidateBankAsync(IServiceProvider services, QuestionBank bank, CancellationToken cancellationToken)
    {
        var details = new ValidationResultDetails();

        if (services.GetRequiredService<IQuestionBankManager>() is QuestionBankManager manager)
        {
            foreach (var error in (await manager.ValidateBankAsync(bank, cancellationToken)).Errors)
            {
                details.Fail(new ValidationResult(error));
            }
        }

        return details;
    }

    /// <summary>
    /// Saves a bank as its form does, through the bank manager.
    /// </summary>
    public static async ValueTask SaveBankAsync(IServiceProvider services, QuestionBank bank, bool isNew, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<IQuestionBankManager>().SaveBankAsync(bank, isNew, cancellationToken);

        if (!result.Succeeded)
        {
            throw new ValidationException(string.Join(" ", result.Errors));
        }
    }

    /// <summary>
    /// Deletes a bank with its questions, as its page does. Published surveys keep the questions they drew.
    /// </summary>
    public static async ValueTask<bool> DeleteBankAsync(IServiceProvider services, QuestionBank bank, CancellationToken cancellationToken)
        => await services.GetRequiredService<IQuestionBankManager>().DeleteBankAsync(bank.ItemId, cancellationToken);

    /// <summary>
    /// Finds a template by its id.
    /// </summary>
    public static async ValueTask<SurveyTemplate> FindTemplateAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
        => await services.GetRequiredService<SurveyTemplateStore>().FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Lists templates in their order, as the templates page does: the text matches the title or name.
    /// </summary>
    public static async ValueTask<PageResult<SurveyTemplate>> ListTemplatesAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query?.Page ?? 1);
        var pageSize = Math.Max(1, query?.PageSize ?? 20);
        var text = query?.Text;
        var all = (await services.GetRequiredService<SurveyTemplateStore>().ListOrderedAsync(cancellationToken))
            .Where(template => string.IsNullOrWhiteSpace(text)
                || (template.Title?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
                || (template.Name?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToList();

        return new PageResult<SurveyTemplate>
        {
            Count = all.Count,
            Entries = [.. all.Skip((page - 1) * pageSize).Take(pageSize)],
        };
    }

    /// <summary>
    /// Makes a new template owned by the caller, as the Add Template page does.
    /// </summary>
    public static ValueTask<SurveyTemplate> NewTemplateAsync(IServiceProvider services, CancellationToken cancellationToken)
        => ValueTask.FromResult(services.GetRequiredService<SurveyTemplateEditor>().New(services.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext?.User));

    /// <summary>
    /// The template editor checked the fields while its editor was posted, so nothing is left to check.
    /// </summary>
    public static ValueTask<ValidationResultDetails> ValidateTemplateAsync(IServiceProvider services, SurveyTemplate template, CancellationToken cancellationToken)
        => ValueTask.FromResult(new ValidationResultDetails());

    /// <summary>
    /// Saves a template as the template page does.
    /// </summary>
    public static async ValueTask SaveTemplateAsync(IServiceProvider services, SurveyTemplate template, bool isNew, CancellationToken cancellationToken)
        => await services.GetRequiredService<SurveyTemplateEditor>().SaveAsync(template, isNew, cancellationToken);

    /// <summary>
    /// Removes a template, as the template page does. Surveys made from it keep their questions.
    /// </summary>
    public static async ValueTask<bool> DeleteTemplateAsync(IServiceProvider services, SurveyTemplate template, CancellationToken cancellationToken)
        => await services.GetRequiredService<SurveyTemplateStore>().DeleteAsync(template, cancellationToken);
}
