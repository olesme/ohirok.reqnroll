using Gherkin.Ast;
using Reqnroll.Parser;

namespace Ohirok.Repeat
{
    /// <summary>
    /// Turns <c>@repeat:N</c> into N Examples blocks, so Reqnroll generates N tests through its own Scenario Outline
    /// support (row tests on every runner, one pickle per test).
    /// <para>
    /// The count comes from the most specific level that declares it: the scenario's tags, else its rule's, else the
    /// feature's. The tag is removed from those levels and put on the generated Examples blocks, so every generated
    /// test carries it. Each block has a <c>Repeat</c> column with the number of the run (1 to N). A Scenario Outline
    /// keeps its Examples: each block is repeated N times, except a block that already has a <c>Repeat</c> column.
    /// </para>
    /// </summary>
    public sealed class RepeatTransformation
    {
        public const string TagName = "repeat";
        public const string Column = "Repeat";

        public ReqnrollDocument Transform(ReqnrollDocument document)
        {
            if (document.ReqnrollFeature == null) return document;

            var feature = document.ReqnrollFeature;
            var featureRepeat = Extract(feature.Tags, out var featureTags);
            var language = feature.Language ?? "en";
            var examplesKeyword = new ReqnrollGherkinDialectProvider(language).GetDialect(language, feature.Location).ExamplesKeywords
                .FirstOrDefault(k => k.Trim().Length > 0)?.Trim() ?? "Examples";

            var changed = featureRepeat != null;
            var children = new List<IHasLocation>();
            foreach (var child in feature.Children)
            {
                switch (child)
                {
                    case Scenario scenario:
                        children.Add(Expand(scenario, featureRepeat, examplesKeyword, ref changed));
                        break;
                    case Rule rule:
                        var ruleRepeat = Extract(rule.Tags, out var ruleTags);
                        changed |= ruleRepeat != null;
                        var inherited = ruleRepeat ?? featureRepeat;
                        var ruleChildren = rule.Children
                            .Select(c => c is Scenario s ? Expand(s, inherited, examplesKeyword, ref changed) : c)
                            .ToArray();
                        children.Add(new Rule(ruleTags, rule.Location, rule.Keyword, rule.Name, rule.Description, ruleChildren));
                        break;
                    default:
                        children.Add(child);
                        break;
                }
            }

            if (!changed) return document;

            var transformedFeature = new ReqnrollFeature(featureTags, feature.Location, feature.Language, feature.Keyword,
                feature.Name, feature.Description, children);
            return new ReqnrollDocument(transformedFeature, document.Comments, document.DocumentLocation);
        }

        IHasLocation Expand(Scenario scenario, Repetition? inherited, string examplesKeyword, ref bool changed)
        {
            var own = Extract(scenario.Tags, out var scenarioTags);
            var repetition = own ?? inherited;
            if (repetition == null) return scenario;
            changed = true;

            var existing = scenario.Examples?.ToArray() ?? [];
            var examples = existing.Length == 0
                ? Runs(repetition).Select(run => Single(repetition, run, examplesKeyword)).ToArray()
                : existing.SelectMany(block => ExpandExamples(block, repetition)).ToArray();

            return new ScenarioOutline(scenarioTags, scenario.Location, scenario.Keyword, scenario.Name, scenario.Description,
                scenario.Steps, examples);
        }

        static Examples Single(Repetition repetition, int run, string examplesKeyword)
        {
            var location = repetition.Tag.Location;
            return new Examples(
                [repetition.Tag],
                location,
                examplesKeyword,
                Describe(repetition, run),
                "",
                new TableRow(location, [new TableCell(location, Column)]),
                [new TableRow(location, [new TableCell(location, run.ToString())])]);
        }

        static IEnumerable<Examples> ExpandExamples(Examples block, Repetition repetition)
        {
            // Reqnroll's parser rejects an Examples block without a table, so every block here has a header.
            if (block.TableHeader.Cells.Any(c => string.Equals(c.Value, Column, StringComparison.OrdinalIgnoreCase)))
            {
                yield return block;
                yield break;
            }

            var location = repetition.Tag.Location;
            foreach (var run in Runs(repetition))
            {
                var header = new TableRow(block.TableHeader.Location, [.. block.TableHeader.Cells, new TableCell(location, Column)]);
                var body = (block.TableBody ?? []).Select(row => new TableRow(row.Location,
                    [.. row.Cells, new TableCell(location, run.ToString())])).ToArray();
                var name = string.IsNullOrWhiteSpace(block.Name) ? Describe(repetition, run) : $"{block.Name} ({Describe(repetition, run)})";
                yield return new Examples([.. block.Tags ?? [], repetition.Tag], block.Location, block.Keyword, name,
                    block.Description, header, body);
            }
        }

        static IEnumerable<int> Runs(Repetition repetition) => Enumerable.Range(1, repetition.Count);

        static string Describe(Repetition repetition, int run) => $"{Column}: {run} of {repetition.Count}";

        /// <summary>The count of one level, or null when it has no repeat tag; the tag is removed from the remaining tags.</summary>
        static Repetition? Extract(IEnumerable<Tag> tags, out Tag[] remaining)
        {
            Repetition? found = null;
            var rest = new List<Tag>();
            foreach (var tag in tags ?? [])
            {
                var name = tag.Name.TrimStart('@');
                var colon = name.IndexOf(':');
                var key = colon < 0 ? name : name.Substring(0, colon);
                if (!string.Equals(key, TagName, StringComparison.OrdinalIgnoreCase))
                {
                    rest.Add(tag);
                    continue;
                }

                var value = colon < 0 ? "" : name.Substring(colon + 1).Trim();
                if (!int.TryParse(value, out var count) || count < 1)
                    throw new SemanticParserException($"The repeat tag {tag.Name} needs a positive number: write @{TagName}:<count>.", tag.Location);
                if (found != null)
                    throw new SemanticParserException($"The repeat tag {tag.Name} is a second repeat tag on the same level.", tag.Location);
                found = new Repetition(count, tag);
            }
            remaining = [.. rest];
            return found;
        }

        sealed class Repetition(int count, Tag tag)
        {
            public int Count { get; } = count;
            public Tag Tag { get; } = tag;
        }
    }
}
