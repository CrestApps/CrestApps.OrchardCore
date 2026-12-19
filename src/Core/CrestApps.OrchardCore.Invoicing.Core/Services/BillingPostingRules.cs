using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Invoicing.Core.Indexes
{
    /// <summary>
    /// Indexes a billing posting rule by name, source and whether it runs.
    /// </summary>
    public sealed class BillingPostingRuleIndex : CrestApps.Core.Data.YesSql.Indexes.CatalogItemIndex
    {
        public string Name { get; set; }

        public string SourceType { get; set; }

        public bool Enabled { get; set; }
    }

    /// <summary>
    /// Maps <see cref="BillingPostingRule"/> to <see cref="BillingPostingRuleIndex"/>.
    /// </summary>
    public sealed class BillingPostingRuleIndexProvider : IndexProvider<BillingPostingRule>
    {
        public BillingPostingRuleIndexProvider()
        {
            CollectionName = InvoicingConstants.CollectionName;
        }

        /// <inheritdoc/>
        public override void Describe(DescribeContext<BillingPostingRule> context)
            => context
                .For<BillingPostingRuleIndex>()
                .ExclusiveToDocumentType()
                .SingleRecordPerDocument()
                .Map(rule => new BillingPostingRuleIndex
                {
                    ItemId = rule.ItemId,
                    Name = rule.Name is { Length: > InvoiceIndexProvider.TextLength } name ? name[..InvoiceIndexProvider.TextLength] : rule.Name,
                    SourceType = rule.SourceType is { Length: > BillableItemReviewIndexProvider.KindLength } source ? source[..BillableItemReviewIndexProvider.KindLength] : rule.SourceType,
                    Enabled = rule.Enabled,
                });
    }
}

namespace CrestApps.OrchardCore.Invoicing.Core.Services
{
    /// <summary>
    /// The YesSql store of the billing posting rules.
    /// </summary>
    public interface IBillingPostingRuleStore : ICatalog<BillingPostingRule>
    {
        /// <summary>
        /// Lists the rules that run, by name.
        /// </summary>
        /// <param name="cancellationToken">A token to cancel the work.</param>
        /// <returns>The rules.</returns>
        Task<IReadOnlyList<BillingPostingRule>> ListEnabledAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Finds the rule with a name, whatever its case.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="cancellationToken">A token to cancel the work.</param>
        /// <returns>The rule, or <see langword="null"/>.</returns>
        Task<BillingPostingRule> FindByNameAsync(string name, CancellationToken cancellationToken = default);
    }

    /// <inheritdoc cref="IBillingPostingRuleStore"/>
    public sealed class BillingPostingRuleStore : DocumentCatalog<BillingPostingRule, BillingPostingRuleIndex>, IBillingPostingRuleStore
    {
        public BillingPostingRuleStore(ISession session)
            : base(session)
        {
            CollectionName = InvoicingConstants.CollectionName;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BillingPostingRule>> ListEnabledAsync(CancellationToken cancellationToken = default)
            => [.. await Session.Query<BillingPostingRule, BillingPostingRuleIndex>(index => index.Enabled, collection: CollectionName)
                .OrderBy(index => index.Name)
                .ListAsync(cancellationToken)];

        /// <inheritdoc/>
        public async Task<BillingPostingRule> FindByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var trimmed = name.Trim();

            return await Session.Query<BillingPostingRule, BillingPostingRuleIndex>(index => index.Name == trimmed, collection: CollectionName)
                .FirstOrDefaultAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Stamps posting rules and checks they have a name and a source.
    /// </summary>
    public sealed class BillingPostingRuleHandler : CatalogEntryHandlerBase<BillingPostingRule>
    {
        private readonly IClock _clock;

        internal readonly IStringLocalizer S;

        public BillingPostingRuleHandler(IClock clock, IStringLocalizer<BillingPostingRuleHandler> stringLocalizer)
        {
            _clock = clock;
            S = stringLocalizer;
        }

        /// <inheritdoc/>
        public override Task InitializedAsync(InitializedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public override Task UpdatingAsync(UpdatingContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        {
            context.Model.ModifiedUtc = _clock.UtcNow;

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public override Task ValidatingAsync(ValidatingContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
        {
            var rule = context.Model;

            rule.Name = rule.Name?.Trim();
            rule.SourceType = rule.SourceType?.Trim();

            if (string.IsNullOrEmpty(rule.Name))
            {
                context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(BillingPostingRule.Name)]));
            }

            if (string.IsNullOrEmpty(rule.SourceType))
            {
                context.Result.Fail(new ValidationResult(S["Choose the source whose items the rule approves."], [nameof(BillingPostingRule.SourceType)]));
            }

            if (rule.MaximumAmount is < 0m)
            {
                context.Result.Fail(new ValidationResult(S["The largest amount can't be negative."], [nameof(BillingPostingRule.MaximumAmount)]));
            }

            if (rule.CreatedUtc == default)
            {
                rule.CreatedUtc = _clock.UtcNow;
            }

            return Task.CompletedTask;
        }
    }
}
