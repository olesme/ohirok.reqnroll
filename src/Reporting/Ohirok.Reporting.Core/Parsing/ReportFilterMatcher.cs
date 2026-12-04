using Ohirok.CustomBindings;
using Ohirok.Reporting.Config;
using Ohirok.Reporting.Model;

namespace Ohirok.Reporting.Parsing
{
    /// <summary>
    /// Matches a scenario against the configured reporting.filters groups with Ohirok.CustomBindings.FilterHelper. Every
    /// group yields at least one ReportFilterMatch per scenario: the first matching option (every matching one with
    /// allowMultipleMatches), one per value found for a group with a "match" prefix, or the group's "Other" bucket.
    /// </summary>
    public static class ReportFilterMatcher
    {
        public static List<ReportFilterMatch> Match(ReportScenario scenario, List<ReportFilterGroup> groups)
        {
            var result = new List<ReportFilterMatch>();
            if (groups == null || groups.Count == 0)
                return result;

            var states = FilterHelper.GenerateStates(["", "@"], [.. scenario.Tags])
                .Concat(FilterHelper.GenerateStates(["#"], [.. scenario.Hashtags]))
                .ToArray();

            foreach (var group in groups)
            {
                var matches = string.IsNullOrEmpty(group.Match) ? Options(group, states) : Values(group, states);

                if (matches.Count == 0)
                    matches.Add(new ReportFilterMatch { Group = group.Name, Label = group.OtherLabel, Bg = group.OtherBg, Fg = group.OtherFg });

                result.AddRange(matches);
            }

            return result;
        }

        private static List<ReportFilterMatch> Options(ReportFilterGroup group, string[] states) =>
            group.Options
                .Where(o => states.Any(s => FilterHelper.Matches(s, o.Match)))
                .GroupBy(o => o.Label)
                .Select(g => g.First())
                .Take(group.AllowMultipleMatches ? int.MaxValue : 1)
                .Select(o => new ReportFilterMatch { Group = group.Name, Label = o.Label, Bg = o.Bg, Fg = o.Fg })
                .ToList();

        private static List<ReportFilterMatch> Values(ReportFilterGroup group, string[] states)
        {
            var prefix = group.Match.Substring(0, group.Match.Length - 1);

            if (group.Options.Count > 0 || prefix.Length == 0 || !group.Match.EndsWith("*", StringComparison.Ordinal) || prefix.IndexOfAny(['*', '?']) >= 0)
                throw new InvalidOperationException(
                    $"reporting.filters '{group.Name}': 'match' is a tag prefix followed by '*', such as '@area:*', and replaces 'options'.");

            return states
                .Where(s => s.Length > prefix.Length && s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Substring(prefix.Length))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(v => new ReportFilterMatch { Group = group.Name, Label = v, Bg = group.Bg, Fg = group.Fg })
                .ToList();
        }
    }
}
