using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Turns the grade book of a Moodle course into weights and categories. Moodle nests categories and has nine ways to work
/// out a grade; a course here has one level of categories, each with a weighted mean and a number of lowest scores to
/// leave out. What fits gives the same grade, and what does not is told.
/// </summary>
internal static class MoodleGradePlanner
{
    // The weight field of a course takes two decimals, so shares are kept as percentages.
    private const int Decimals = 2;

    /// <summary>
    /// Plans the grading of a course.
    /// </summary>
    /// <param name="categories">The categories in Moodle.</param>
    /// <param name="items">What is graded in Moodle.</param>
    /// <returns>The plan.</returns>
    public static MoodleGradePlan Plan(IEnumerable<MoodleGradeCategory> categories, IEnumerable<MoodleGradeItem> items)
    {
        var plan = new MoodleGradePlan();
        var all = categories.ToList();
        var graded = items.Where(item => item.HasPoints).ToList();
        var root = all.Find(category => string.IsNullOrEmpty(category.ParentId));

        if (root is null)
        {
            foreach (var item in graded.Where(item => !item.IsCourse && !item.IsCategory))
            {
                plan.Items[item.Id] = (1, null);
            }

            return plan;
        }

        var book = new Book(plan, all.ToLookup(category => category.ParentId, StringComparer.Ordinal), graded);

        book.NoteGaps(root, isTop: false);

        foreach (var (child, weight) in book.Weigh(root))
        {
            if (child.Category is null)
            {
                plan.Items[child.Item.Id] = (weight, null);
            }
            else
            {
                book.AddCategory(child.Category, weight);
            }
        }

        return plan;
    }

    private sealed class Book
    {
        private readonly MoodleGradePlan _plan;
        private readonly ILookup<string, MoodleGradeCategory> _children;
        private readonly Dictionary<string, MoodleGradeItem> _totals;
        private readonly ILookup<string, MoodleGradeItem> _items;

        public Book(MoodleGradePlan plan, ILookup<string, MoodleGradeCategory> children, List<MoodleGradeItem> graded)
        {
            _plan = plan;
            _children = children;
            _totals = graded.Where(item => item.IsCategory && item.CategoryId is not null).DistinctBy(item => item.CategoryId).ToDictionary(item => item.CategoryId, StringComparer.Ordinal);
            _items = graded.Where(item => !item.IsCategory && !item.IsCourse).ToLookup(item => item.CategoryId, StringComparer.Ordinal);
        }

        /// <summary>
        /// Adds a category of the top level. Those below it are spread over it by their share, which gives the same grade.
        /// </summary>
        public void AddCategory(MoodleGradeCategory category, decimal weight)
        {
            var children = Weigh(category);
            var id = "moodle-" + category.Id;

            NoteGaps(category, isTop: true);

            _plan.Categories.Add(new GradeCategory
            {
                Id = id,
                Name = category.Name,
                Weight = weight,
                DropLowest = HasNested(children) ? 0 : CountDropped(category, children.Count),
            });

            if (!HasNested(children))
            {
                foreach (var (child, childWeight) in children)
                {
                    _plan.Items[child.Item.Id] = (childWeight, id);
                }

                return;
            }

            Spread(children, 100, id);
        }

        /// <summary>
        /// Gets what a category holds with the weight of each.
        /// </summary>
        public List<(Child Child, decimal Weight)> Weigh(MoodleGradeCategory category)
        {
            var children = _items[category.Id].Select(item => new Child(item, null))
                .Concat(_children[category.Id].Where(child => _totals.ContainsKey(child.Id)).Select(child => new Child(_totals[child.Id], child)))
                .ToList();
            var usesShares = category.Method == MoodleGradeMethods.Natural && children.Exists(child => child.Item.IsShareSet);
            var weights = children.ConvertAll(child => (child, Weight: Weigh(category, child.Item, usesShares)));
            var counting = weights.Where(pair => pair.Weight > 0).Select(pair => pair.Weight).Distinct().ToList();

            // Equal weights are shown as 1, as a course without any has them.
            return counting.Count == 1 ? weights.ConvertAll(pair => (pair.child, pair.Weight > 0 ? 1m : 0m)) : weights;
        }

        /// <summary>
        /// Tells what of a category has no counterpart.
        /// </summary>
        public void NoteGaps(MoodleGradeCategory category, bool isTop)
        {
            var children = Weigh(category);

            if (children.Count > 1 && MethodGap(category.Method) is { } method)
            {
                Note(method, Name(category));
            }

            if (CountDropped(category, children.Count) > 0 && (!isTop || HasNested(children)))
            {
                Note(MoodleReasons.GradeDropped, Name(category));
            }

            foreach (var (child, _) in children)
            {
                if (IsExtraCredit(category.Method, child.Item))
                {
                    Note(MoodleReasons.GradeExtraCredit, child.Name);
                }

                if (child.Item.HasFormula)
                {
                    Note(MoodleReasons.GradeFormula, child.Name);
                }
            }
        }

        private void Spread(List<(Child Child, decimal Weight)> children, decimal share, string id)
        {
            var total = children.Sum(child => child.Weight);

            foreach (var (child, weight) in children)
            {
                var part = total == 0 ? 0 : share * weight / total;

                if (child.Category is null)
                {
                    _plan.Items[child.Item.Id] = (Math.Round(part, Decimals, MidpointRounding.AwayFromZero), id);

                    continue;
                }

                NoteGaps(child.Category, isTop: false);
                Spread(Weigh(child.Category), part, id);
            }
        }

        private void Note(string code, string name)
            => _plan.Gaps.Add(new ImportReason(code, [name]));

        private static string Name(MoodleGradeCategory category)
            => string.IsNullOrEmpty(category.ParentId) ? string.Empty : category.Name;

        private static bool HasNested(List<(Child Child, decimal Weight)> children)
            => children.Exists(child => child.Child.Category is not null);

        private static int CountDropped(MoodleGradeCategory category, int count)
            => category.KeepHighest > 0 ? Math.Max(count - category.KeepHighest, 0) : Math.Min(category.DropLowest, Math.Max(count - 1, 0));

        private static decimal Weigh(MoodleGradeCategory category, MoodleGradeItem item, bool usesShares)
        {
            if (IsExtraCredit(category.Method, item))
            {
                return 0;
            }

            var weight = category.Method switch
            {
                MoodleGradeMethods.WeightedMean => item.Coefficient,
                MoodleGradeMethods.SimpleWeightedMean => item.Maximum - item.Minimum,
                MoodleGradeMethods.Natural => usesShares ? item.Share * 100 : item.Maximum - item.Minimum,
                _ => 1,
            };

            return Math.Round(Math.Max(weight, 0), Decimals, MidpointRounding.AwayFromZero);
        }

        private static bool IsExtraCredit(int method, MoodleGradeItem item)
            => item.Coefficient > 0 && method is MoodleGradeMethods.SimpleWeightedMean or MoodleGradeMethods.MeanWithExtraCredits or MoodleGradeMethods.Natural;

        private static string MethodGap(int method)
            => method switch
            {
                MoodleGradeMethods.Median => MoodleReasons.GradeMedian,
                MoodleGradeMethods.Lowest => MoodleReasons.GradeLowest,
                MoodleGradeMethods.Highest => MoodleReasons.GradeHighest,
                MoodleGradeMethods.Mode => MoodleReasons.GradeMode,
                _ => null,
            };
    }

    private sealed record Child(MoodleGradeItem Item, MoodleGradeCategory Category)
    {
        public string Name
            => Category?.Name ?? Item.Name ?? Item.Id;
    }
}
