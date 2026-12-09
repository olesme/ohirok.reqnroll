using System.CodeDom;
using System.Runtime.CompilerServices;
using Gherkin.Ast;
using Ohirok.GenerationInterceptor.Contexts;
using Reqnroll.Parser;
using Reqnroll.UnitTestProvider;

namespace Ohirok.Parallel
{
    /// <summary>
    /// Carries out the parallelism tags of scenarios (<c>@sequential</c>, <c>@exclusive</c>, <c>@parallel:...</c>) and the
    /// rules and default limit of the <c>parallel</c> configuration. In <c>runner</c> mode it puts the attributes of the
    /// unit test provider on the generated test.
    /// </summary>
    internal sealed class ParallelScenarioInterceptor(UnitTestProviderConfiguration unitTestProviderConfiguration)
        : Ohirok.GenerationInterceptor.Core.GenerationInterceptor
    {
        static readonly ConditionalWeakTable<ParallelSection, ParallelClassifier> Classifiers = new();

        const string GateKey = "__ohirokParallelGate__";

        // Outermost of the plugins' wrappers (the lowest order), so a retried run keeps its place in a gate.
        public override int Order => ParallelConfig.Section.GateInterceptorOrder;

        public override void BeforeScenarioMethod(in ScenarioMethodContext ctx)
        {
            var scenario = ctx;
            var gate = Resolve(ctx, plan => GateMode.Express(plan, scenario.IsOutline, scenario.GenCtx.TestClass.Name, scenario.Method.Name), onlyMode: "gate");
            if (gate == null) return;

            ctx.GenCtx.CustomData[GateKey] = true;
            ctx.Add($"await Ohirok.Parallel.ScenarioGate.RunAsync(testRunner, \"{gate.Key}\", {gate.Limit}, async () =>\n{{");
        }

        public override void AfterScenarioMethod(in ScenarioMethodContext ctx)
        {
            if (ctx.GenCtx.CustomData.Remove(GateKey))
                ctx.Add("});");

            var scenario = ctx;
            var expression = Resolve(ctx, plan => RunnerMode.Express(
                unitTestProviderConfiguration.UnitTestProvider, plan, scenario.IsOutline, scenario.GenCtx.TestClass.Name, scenario.Method.Name), onlyMode: "runner");
            if (expression != null)
                Apply(ctx, expression);
        }

        /// <summary>The result of <paramref name="carryOut"/> for the plan of the scenario, when the configured mode is
        /// <paramref name="onlyMode"/> and the scenario has a plan; otherwise null. Problems are reported at the scenario.</summary>
        T? Resolve<T>(in ScenarioMethodContext ctx, Func<ParallelPlan, T?> carryOut, string onlyMode) where T : class
        {
            var section = ParallelConfig.Section;
            var location = ctx.Scenario?.Location ?? ctx.ScenarioOutline?.Location;
            try
            {
                var mode = section.Mode.ToLowerInvariant();
                if (mode != "runner" && mode != "gate")
                    throw new InvalidOperationException($"parallel.mode \"{section.Mode}\" is not known: use \"runner\" or \"gate\".");
                if (mode != onlyMode) return null;

                var classifier = Classifiers.GetValue(section, s => new ParallelClassifier(s));
                var plan = classifier.Classify(Names(ctx.ScenarioTags), Names(ctx.RuleTags), Names(ctx.Feature.Tags));
                if (plan == null) return null;

                RequireFeatureExclusiveNotOverridden(classifier, ctx, plan);
                return carryOut(plan);
            }
            catch (InvalidOperationException ex)
            {
                throw new SemanticParserException(ex.Message, location ?? default);
            }
        }

        static IEnumerable<string> Names(IEnumerable<Tag>? tags) => (tags ?? []).Select(t => t.Name);

        /// <summary>An attribute on the test class cannot be undone by one scenario, so a scenario of an exclusive feature
        /// may not ask for anything else.</summary>
        static void RequireFeatureExclusiveNotOverridden(ParallelClassifier classifier, in ScenarioMethodContext ctx, ParallelPlan plan)
        {
            if (plan.Source == ParallelSource.Feature) return;
            var featurePlan = classifier.Classify([], [], Names(ctx.Feature.Tags));
            if (featurePlan is { Kind: ParallelKind.Exclusive, Source: ParallelSource.Feature })
                throw new InvalidOperationException(
                    $"The scenario \"{ctx.ScenarioName}\" asks for another kind of parallelism, but its feature is @exclusive, which covers every scenario of it.");
        }

        static void Apply(in ScenarioMethodContext ctx, RunnerExpression expression)
        {
            var testClass = ctx.GenCtx.TestClass;

            foreach (var attribute in expression.Attributes)
            {
                var declaration = attribute.TypeArgument != null
                    ? new CodeAttributeDeclaration(new CodeTypeReference(attribute.Name, new CodeTypeReference(attribute.TypeArgument)))
                    : new CodeAttributeDeclaration(attribute.Name);
                if (attribute.Argument != null)
                    declaration.Arguments.Add(new CodeAttributeArgument(new CodePrimitiveExpression(attribute.Argument)));

                var target = attribute.Target == AttributeTarget.Class ? testClass.CustomAttributes : ctx.Method.CustomAttributes;
                if (!Has(target, declaration))
                    target.Add(declaration);
            }

            if (expression.ScenarioLimiter != null)
                AddType(ctx, Limiter(expression.ScenarioLimiter));
            if (expression.ExclusiveCollection)
                AddType(ctx, ExclusiveCollection(testClass.Name));
        }

        static bool Has(CodeAttributeDeclarationCollection attributes, CodeAttributeDeclaration declaration)
            => attributes.Cast<CodeAttributeDeclaration>().Any(a => a.Name == declaration.Name && a.Arguments.Count == declaration.Arguments.Count);

        static void AddType(in ScenarioMethodContext ctx, CodeTypeDeclaration type)
        {
            var types = ctx.GenCtx.Namespace.Types;
            if (!types.Cast<CodeTypeDeclaration>().Any(t => t.Name == type.Name))
                types.Add(type);
        }

        /// <summary>TUnit's limiter of a scenario: a type with the limit, which TUnit's attribute names.</summary>
        static CodeTypeDeclaration Limiter(ScenarioLimiter limiter)
        {
            var type = new CodeTypeDeclaration(limiter.Name) { IsClass = true, TypeAttributes = System.Reflection.TypeAttributes.Public };
            type.BaseTypes.Add("TUnit.Core.Interfaces.IParallelLimit");
            var property = new CodeMemberProperty
            {
                Name = "Limit",
                Type = new CodeTypeReference(typeof(int)),
                Attributes = MemberAttributes.Public | MemberAttributes.Final,
                HasGet = true,
            };
            property.GetStatements.Add(new CodeMethodReturnStatement(new CodePrimitiveExpression(limiter.Limit)));
            type.Members.Add(property);
            return type;
        }

        /// <summary>xUnit's definition of a collection that switches parallelization off, for the test class of a feature.</summary>
        static CodeTypeDeclaration ExclusiveCollection(string featureClass)
        {
            var type = new CodeTypeDeclaration(featureClass + "_Exclusive") { IsClass = true, TypeAttributes = System.Reflection.TypeAttributes.Public };
            var definition = new CodeAttributeDeclaration("Xunit.CollectionDefinitionAttribute");
            definition.Arguments.Add(new CodeAttributeArgument(new CodePrimitiveExpression(RunnerMode.ExclusiveCollectionName(featureClass))));
            definition.Arguments.Add(new CodeAttributeArgument("DisableParallelization", new CodePrimitiveExpression(true)));
            type.CustomAttributes.Add(definition);
            return type;
        }
    }
}
