using System.CodeDom;
using Gherkin.Ast;
using Reqnroll.Parser;

namespace Ohirok.Ignore
{
    /// <summary>
    /// Tags that ignore scenarios with a reason. Reqnroll's own <c>@ignore</c> does the ignoring, so nothing about it
    /// changes per runner: the scenarios an alias covers get <c>@ignore</c> before generation, and the ignore attribute
    /// Reqnroll then generates for the test gets the alias's reason instead of its generic text.
    /// </summary>
    public sealed class ScenarioIgnore
    {
        const string IgnoreTag = "@ignore";
        readonly (string Tag, string Reason)[] _aliases;

        public ScenarioIgnore(IDictionary<string, string>? tags)
        {
            _aliases = (tags ?? new Dictionary<string, string>())
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                .Select(kv => ("@" + kv.Key.Trim().TrimStart('@'), (kv.Value ?? "").Trim()))
                .Where(a => !string.Equals(a.Item1, IgnoreTag, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        /// <summary>The reason of the most specific alias among the tags of a scenario, its rule and its feature
        /// (in that order), or null when none of them is an alias. An alias without a reason gives its own name.</summary>
        public string? ReasonFor(IEnumerable<Tag>? scenarioTags, IEnumerable<Tag>? ruleTags, IEnumerable<Tag>? featureTags)
            => ReasonFor(Names(scenarioTags), Names(ruleTags), Names(featureTags));

        /// <summary>The same from tag names, with or without the <c>@</c> (at run time Reqnroll gives them without it).</summary>
        public string? ReasonFor(IEnumerable<string>? scenarioTags, IEnumerable<string>? ruleTags, IEnumerable<string>? featureTags)
        {
            if (_aliases.Length == 0) return null;
            foreach (var level in new[] { scenarioTags, ruleTags, featureTags })
                foreach (var tag in level ?? [])
                    foreach (var (alias, reason) in _aliases)
                        if (string.Equals("@" + tag.TrimStart('@'), alias, StringComparison.OrdinalIgnoreCase))
                            return reason.Length > 0 ? reason : alias.Substring(1);
            return null;
        }

        static IEnumerable<string> Names(IEnumerable<Tag>? tags) => (tags ?? []).Select(t => t.Name);

        /// <summary>Adds <c>@ignore</c> to every scenario an alias covers, on the scenario itself (also when the alias is on
        /// its rule or feature), so each test gets its own ignore attribute to carry the reason.</summary>
        public ReqnrollDocument Transform(ReqnrollDocument document)
        {
            var feature = document.ReqnrollFeature;
            if (_aliases.Length == 0 || feature == null) return document;

            var changed = false;
            var children = new List<IHasLocation>();
            foreach (var child in feature.Children)
            {
                switch (child)
                {
                    case Scenario scenario:
                        children.Add(Ignore(scenario, null, feature.Tags, ref changed));
                        break;
                    case Rule rule:
                        var ruleChanged = false;
                        var ruleChildren = rule.Children
                            .Select(c => c is Scenario s ? Ignore(s, rule.Tags, feature.Tags, ref ruleChanged) : c)
                            .ToArray();
                        if (ruleChanged)
                        {
                            changed = true;
                            children.Add(new Rule(rule.Tags?.ToArray() ?? [], rule.Location, rule.Keyword, rule.Name, rule.Description, ruleChildren));
                        }
                        else children.Add(rule);
                        break;
                    default:
                        children.Add(child);
                        break;
                }
            }

            if (!changed) return document;

            var transformedFeature = new ReqnrollFeature(feature.Tags?.ToArray() ?? [], feature.Location, feature.Language,
                feature.Keyword, feature.Name, feature.Description, children);
            return new ReqnrollDocument(transformedFeature, document.Comments, document.DocumentLocation);
        }

        Scenario Ignore(Scenario scenario, IEnumerable<Tag>? ruleTags, IEnumerable<Tag>? featureTags, ref bool changed)
        {
            var own = scenario.Tags?.ToArray() ?? [];
            if (ReasonFor(own, ruleTags, featureTags) == null) return scenario;
            if (own.Any(t => string.Equals(t.Name, IgnoreTag, StringComparison.OrdinalIgnoreCase))) return scenario;
            changed = true;

            Tag[] tags = [.. own, new Tag(scenario.Location, IgnoreTag)];
            var examples = scenario.Examples?.ToArray() ?? [];
            return scenario is ScenarioOutline
                ? new ScenarioOutline(tags, scenario.Location, scenario.Keyword, scenario.Name, scenario.Description, scenario.Steps, examples)
                : new Scenario(tags, scenario.Location, scenario.Keyword, scenario.Name, scenario.Description, scenario.Steps, examples);
        }

        /// <summary>
        /// Puts the reason on the ignore attribute that Reqnroll's provider for <paramref name="unitTestProvider"/>
        /// generated for the test method. Returns whether it did.
        /// <para>
        /// TEMPORARY. Reqnroll's <c>IUnitTestGeneratorProvider.SetTestMethodIgnore</c> takes no reason: each provider
        /// writes its own fixed text ("Ignored scenario", "Ignored" or none). Until Reqnroll can carry a reason through it
        /// (https://github.com/orgs/reqnroll/discussions/1097), the attribute written by each of Reqnroll's own providers
        /// is changed here; the ignoring itself is Reqnroll's (<c>@ignore</c>) for every runner. Any other provider keeps
        /// its own text.
        /// </para>
        /// </summary>
        public static bool SetReason(string? unitTestProvider, CodeMemberMethod method, string reason)
        {
            switch (unitTestProvider?.ToLowerInvariant())
            {
                case "nunit":
                    return SetMessage(method, "NUnit.Framework.IgnoreAttribute", reason);
                case "mstest":
                case "mstest4":
                    return SetMessage(method, "Microsoft.VisualStudio.TestTools.UnitTesting.IgnoreAttribute", reason);
                case "tunit":
                    return SetMessage(method, "TUnit.Core.SkipAttribute", reason);
                case "xunit":
                case "xunit3":
                    return SetNamed(method, ["Xunit.FactAttribute", "Xunit.TheoryAttribute"], "Skip", reason);
                default:
                    return false;
            }
        }

        static IEnumerable<CodeAttributeDeclaration> Attributes(CodeMemberMethod method, params string[] names) =>
            method.CustomAttributes.Cast<CodeAttributeDeclaration>()
                .Where(a => names.Contains(a.Name.StartsWith("global::", StringComparison.Ordinal) ? a.Name.Substring(8) : a.Name));

        /// <summary>The attribute's message is its first constructor argument; MSTest's has none until one is given.</summary>
        static bool SetMessage(CodeMemberMethod method, string attributeName, string reason)
        {
            var found = false;
            foreach (var attribute in Attributes(method, attributeName))
            {
                var message = attribute.Arguments.Cast<CodeAttributeArgument>().FirstOrDefault(a => string.IsNullOrEmpty(a.Name));
                if (message != null) message.Value = new CodePrimitiveExpression(reason);
                else attribute.Arguments.Insert(0, new CodeAttributeArgument(new CodePrimitiveExpression(reason)));
                found = true;
            }
            return found;
        }

        static bool SetNamed(CodeMemberMethod method, string[] attributeNames, string argument, string reason)
        {
            var found = false;
            foreach (var attribute in Attributes(method, attributeNames))
                if (attribute.Arguments.Cast<CodeAttributeArgument>().FirstOrDefault(a => a.Name == argument) is { } named)
                {
                    named.Value = new CodePrimitiveExpression(reason);
                    found = true;
                }
            return found;
        }
    }
}
