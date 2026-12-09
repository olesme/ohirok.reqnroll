using System.Text.RegularExpressions;

namespace Ohirok.Parallel
{
    /// <summary>Where a plan comes from: the level of the tag that gave it, or the configuration (a rule or the default limit).</summary>
    public enum ParallelSource
    {
        Scenario,
        Rule,
        Feature,
        Configuration,
    }

    /// <summary>What applies to one scenario: the kind, and for <see cref="ParallelKind.Max"/> and
    /// <see cref="ParallelKind.Group"/> the limit.</summary>
    public sealed class ParallelPlan
    {
        public ParallelPlan(ParallelKind kind, int max, string? group, ParallelSource source)
        {
            Kind = kind;
            Max = max;
            Group = group;
            Source = source;
        }

        public ParallelKind Kind { get; }
        public int Max { get; }
        public string? Group { get; }
        public ParallelSource Source { get; }
    }

    /// <summary>
    /// Decides the <see cref="ParallelPlan"/> of a scenario. An explicit tag wins, the one on the most specific level
    /// (scenario, rule, feature). Without one, the first configured rule whose pattern matches a tag of the scenario, its
    /// rule or its feature puts it into that rule's group. Without that, the default limit puts it into the shared
    /// <see cref="ParallelSection.DefaultGroup"/>. Otherwise there is no plan: the runner decides.
    /// </summary>
    public sealed class ParallelClassifier
    {
        readonly ParallelSection _section;
        readonly (string Group, Regex[] Patterns)[] _rules;

        public ParallelClassifier(ParallelSection section)
        {
            _section = section;
            foreach (var group in section.Groups)
            {
                if (!ParallelTag.IsGroupName(group.Key))
                    throw new InvalidOperationException($"The group name \"{group.Key}\" in parallel.groups may contain only letters, digits, - and _.");
                if (group.Value < 1)
                    throw new InvalidOperationException($"parallel.groups.{group.Key} must be 1 or more, not {group.Value}.");
            }

            // The limiter type of a group is named after it, with - and _ the same.
            foreach (var same in section.Groups.Keys.GroupBy(RunnerMode.Identifier).Where(g => g.Count() > 1))
                throw new InvalidOperationException(
                    $"The groups {string.Join(" and ", same.Select(name => $"\"{name}\""))} in parallel.groups differ only in - and _, which name the same type.");

            _rules = section.Rules.Select(rule =>
            {
                RequireGroup(rule.Key, $"parallel.rules.{rule.Key}");
                return (rule.Key, rule.Value.Select(pattern => Compile(pattern, rule.Key)).ToArray());
            }).ToArray();
        }

        public ParallelPlan? Classify(IEnumerable<string> scenarioTags, IEnumerable<string> ruleTags, IEnumerable<string> featureTags)
        {
            var levels = new[] { scenarioTags, ruleTags, featureTags }.Select(level => level.Select(Name).ToArray()).ToArray();

            ParallelSource[] sources = [ParallelSource.Scenario, ParallelSource.Rule, ParallelSource.Feature];
            for (var i = 0; i < levels.Length; i++)
            {
                var tags = levels[i].Where(ParallelTag.IsParallelism).ToArray();
                if (tags.Length == 0) continue;
                if (tags.Length > 1)
                    throw new InvalidOperationException(
                        $"More than one parallelism tag on one level: {string.Join(", ", tags.Select(t => "@" + t))}.");
                if (!ParallelTag.TryParse(tags[0], out var spec, out var error))
                    throw new InvalidOperationException(char.ToUpperInvariant(error[0]) + error.Substring(1) + ".");
                return ToPlan(spec!, sources[i]);
            }

            var all = levels.SelectMany(level => level).ToArray();
            var matching = _rules.Where(rule => all.Any(tag => rule.Patterns.Any(pattern => pattern.IsMatch(tag)))).Select(rule => rule.Group).ToArray();
            if (matching.Length > 1)
                throw new InvalidOperationException(
                    $"The tags of the scenario match the parallel.rules of more than one group ({string.Join(", ", matching)}); " +
                    "make the patterns apart or put @parallel:group:<name> on the scenario.");
            if (matching.Length == 1)
                return GroupPlan(matching[0], ParallelSource.Configuration);

            return _section.DefaultMax > 0
                ? new ParallelPlan(ParallelKind.Group, _section.DefaultMax, ParallelSection.DefaultGroup, ParallelSource.Configuration)
                : null;
        }

        ParallelPlan ToPlan(ParallelSpec spec, ParallelSource source) => spec.Kind switch
        {
            ParallelKind.Max => new ParallelPlan(ParallelKind.Max, spec.Max, null, source),
            ParallelKind.Exclusive => new ParallelPlan(ParallelKind.Exclusive, 0, null, source),
            _ => GroupPlan(RequireGroup(spec.Group!, $"the tag @parallel:group:{spec.Group}"), source),
        };

        ParallelPlan GroupPlan(string group, ParallelSource source) => new(ParallelKind.Group, _section.Groups[group], group, source);

        string RequireGroup(string group, string where)
        {
            if (!_section.Groups.ContainsKey(group))
                throw new InvalidOperationException($"{where} names the group \"{group}\", which is not in parallel.groups.");
            return group;
        }

        static string Name(string tag) => tag.TrimStart('@');

        static Regex Compile(string pattern, string group)
        {
            try
            {
                return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException($"The pattern \"{pattern}\" of parallel.rules.{group} is not a valid regular expression: {ex.Message}", ex);
            }
        }
    }
}
