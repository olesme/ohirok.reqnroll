namespace Ohirok.Parallel
{
    public enum AttributeTarget
    {
        Method,
        Class,
    }

    /// <summary>An attribute to put on the generated test method or class.</summary>
    public sealed class RunnerAttribute
    {
        public RunnerAttribute(AttributeTarget target, string name, string? argument = null, string? typeArgument = null)
        {
            Target = target;
            Name = name;
            Argument = argument;
            TypeArgument = typeArgument;
        }

        public AttributeTarget Target { get; }

        /// <summary>The full name of the attribute class, with <c>Attribute</c>.</summary>
        public string Name { get; }

        /// <summary>The string argument of the attribute, if it has one.</summary>
        public string? Argument { get; }

        /// <summary>The type argument of a generic attribute (<c>ParallelLimiter&lt;T&gt;</c>), if it has one.</summary>
        public string? TypeArgument { get; }
    }

    /// <summary>A limiter type to generate next to the test class, for one scenario with rows.</summary>
    public sealed class ScenarioLimiter
    {
        public ScenarioLimiter(string name, int limit)
        {
            Name = name;
            Limit = limit;
        }

        public string Name { get; }
        public int Limit { get; }
    }

    /// <summary>What the unit test provider needs to carry out a plan.</summary>
    public sealed class RunnerExpression
    {
        public RunnerExpression(IReadOnlyList<RunnerAttribute> attributes, ScenarioLimiter? scenarioLimiter, bool exclusiveCollection)
        {
            Attributes = attributes;
            ScenarioLimiter = scenarioLimiter;
            ExclusiveCollection = exclusiveCollection;
        }

        public IReadOnlyList<RunnerAttribute> Attributes { get; }

        /// <summary>TUnit: a limiter type for the scenario, to generate in the namespace of the test class.</summary>
        public ScenarioLimiter? ScenarioLimiter { get; }

        /// <summary>xUnit: a collection definition that switches parallelization off, to generate in the namespace of the test class.</summary>
        public bool ExclusiveCollection { get; }
    }

    /// <summary>
    /// Carries a plan out with the attributes of the unit test provider. A plan is expressed exactly or not at all: where the
    /// provider has no attribute that means what the tag says, the build fails with what to do instead; nothing is
    /// replaced by a weaker or a stronger rule.
    /// </summary>
    public static class RunnerMode
    {
        const string Gate = "\"parallel\": { \"mode\": \"gate\" }";

        public static string ExclusiveCollectionName(string feature) => "Ohirok.Exclusive." + feature;

        public static RunnerExpression Express(string? provider, ParallelPlan plan, bool hasRows, string feature, string scenario)
        {
            switch (provider?.ToLowerInvariant())
            {
                case "nunit": return NUnit(plan, hasRows);
                case "mstest":
                case "mstest4": return MsTest(plan, hasRows);
                case "xunit":
                case "xunit3": return XUnit(plan, hasRows, feature);
                case "tunit": return TUnit(plan, hasRows, feature, scenario);
                default:
                    throw new InvalidOperationException(
                        $"{Describe(plan)} cannot be carried out with the attributes of this test provider: the runner mode knows NUnit, MSTest, xUnit and TUnit. " +
                        (plan.Kind == ParallelKind.Exclusive ? "No other mode expresses it." : $"Use {Gate}."));
            }
        }

        static RunnerExpression NUnit(ParallelPlan plan, bool hasRows)
        {
            const string NonParallelizable = "NUnit.Framework.NonParallelizableAttribute";
            switch (plan.Kind)
            {
                case ParallelKind.Exclusive when plan.Source == ParallelSource.Feature:
                    return Of(new RunnerAttribute(AttributeTarget.Class, NonParallelizable));
                case ParallelKind.Exclusive when !hasRows:
                    return Of(new RunnerAttribute(AttributeTarget.Method, NonParallelizable));
                case ParallelKind.Exclusive:
                    throw FeatureOnly("NUnit", plan, "the rows of a scenario can be made exclusive only with an attribute on the test class");
                case ParallelKind.Max when plan.Max == 1:
                    return hasRows ? Of(new RunnerAttribute(AttributeTarget.Method, NonParallelizable)) : None;
                case ParallelKind.Max when !hasRows:
                    return None;
                default:
                    throw GateOnly("NUnit", plan);
            }
        }

        static RunnerExpression MsTest(ParallelPlan plan, bool hasRows)
        {
            const string DoNotParallelize = "Microsoft.VisualStudio.TestTools.UnitTesting.DoNotParallelizeAttribute";
            switch (plan.Kind)
            {
                case ParallelKind.Exclusive:
                    return Of(new RunnerAttribute(plan.Source == ParallelSource.Feature ? AttributeTarget.Class : AttributeTarget.Method, DoNotParallelize));
                case ParallelKind.Max when !hasRows:
                    return None;
                case ParallelKind.Max when plan.Max == 1 && plan.Source != ParallelSource.Configuration:
                    throw new InvalidOperationException(
                        $"For MSTest {Describe(plan)} cannot be carried out: its only attribute, DoNotParallelize, keeps every other test away too. " +
                        $"Use @exclusive if that is what you want, or {Gate}.");
                default:
                    throw GateOnly("MSTest", plan);
            }
        }

        static RunnerExpression XUnit(ParallelPlan plan, bool hasRows, string feature)
        {
            switch (plan.Kind)
            {
                case ParallelKind.Exclusive when plan.Source == ParallelSource.Feature:
                    return new RunnerExpression(
                        [new RunnerAttribute(AttributeTarget.Class, "Xunit.CollectionAttribute", ExclusiveCollectionName(feature))], null, true);
                case ParallelKind.Exclusive:
                    throw FeatureOnly("xUnit", plan, "xUnit switches parallelization off per test collection, which is a test class");
                case ParallelKind.Max when !hasRows:
                    return None;
                default:
                    throw GateOnly("xUnit", plan);
            }
        }

        static RunnerExpression TUnit(ParallelPlan plan, bool hasRows, string feature, string scenario)
        {
            const string NotInParallel = "TUnit.Core.NotInParallelAttribute";
            const string ParallelLimiter = "TUnit.Core.ParallelLimiterAttribute";
            switch (plan.Kind)
            {
                case ParallelKind.Exclusive:
                    return Of(new RunnerAttribute(plan.Source == ParallelSource.Feature ? AttributeTarget.Class : AttributeTarget.Method, NotInParallel));
                case ParallelKind.Max when !hasRows:
                    return None;
                case ParallelKind.Max when plan.Max == 1:
                    return Of(new RunnerAttribute(AttributeTarget.Method, NotInParallel, $"scenario:{feature}.{scenario}"));
                case ParallelKind.Max:
                    var name = "Ohirok_Limit_" + Identifier(feature) + "_" + Identifier(scenario);
                    return new RunnerExpression(
                        [new RunnerAttribute(AttributeTarget.Method, ParallelLimiter, null, name)], new ScenarioLimiter(name, plan.Max), false);
                case ParallelKind.Group when plan.Max == 1:
                    return Of(new RunnerAttribute(AttributeTarget.Method, NotInParallel, $"group:{plan.Group}"));
                default:
                    return Of(new RunnerAttribute(AttributeTarget.Method, ParallelLimiter, null, GroupLimiterType(plan.Group!)));
            }
        }

        /// <summary>The name of the limiter type that the source generator emits for a group.</summary>
        public static string GroupLimiterType(string group) => "global::Ohirok.Parallel.Generated.GroupLimit_" + Identifier(group);

        static readonly RunnerExpression None = new([], null, false);

        static RunnerExpression Of(RunnerAttribute attribute) => new([attribute], null, false);

        static InvalidOperationException FeatureOnly(string provider, ParallelPlan plan, string why)
            => new($"For {provider} {Describe(plan)} cannot be carried out: {why}. Put @exclusive on the Feature instead.");

        static InvalidOperationException GateOnly(string provider, ParallelPlan plan)
            => new($"For {provider} {Describe(plan)} cannot be carried out with the attributes of the runner. Use {Gate}.");

        static string Describe(ParallelPlan plan) => plan.Kind switch
        {
            ParallelKind.Exclusive => "@exclusive",
            ParallelKind.Max when plan.Source == ParallelSource.Configuration => $"parallel.defaultMax = {plan.Max}",
            ParallelKind.Max when plan.Max == 1 => "@sequential",
            ParallelKind.Max => $"@parallel:max:{plan.Max}",
            _ => plan.Source == ParallelSource.Configuration
                ? $"the group \"{plan.Group}\" from the configuration"
                : $"@parallel:group:{plan.Group}",
        };

        internal static string Identifier(string value) => new(value.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
    }
}
