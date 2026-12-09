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

        public override int Order => ParallelConfig.Section.GenerationInterceptorOrder;

        public override void AfterScenarioMethod(in ScenarioMethodContext ctx)
        {
            var section = ParallelConfig.Section;
            var location = ctx.Scenario?.Location ?? ctx.ScenarioOutline?.Location;
            try
            {
                var classifier = Classifiers.GetValue(section, s => new ParallelClassifier(s));
                var plan = classifier.Classify(Names(ctx.ScenarioTags), Names(ctx.RuleTags), Names(ctx.Feature.Tags));
                if (plan == null) return;

                RequireFeatureExclusiveNotOverridden(classifier, ctx, plan);

                switch (section.Mode.ToLowerInvariant())
                {
                    case "runner":
                        Express(ctx, plan);
                        break;
                    default:
                        throw new InvalidOperationException($"parallel.mode \"{section.Mode}\" is not known: use \"runner\" or \"gate\".");
                }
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

        void Express(in ScenarioMethodContext ctx, ParallelPlan plan)
        {
            var testClass = ctx.GenCtx.TestClass;
            var expression = RunnerMode.Express(unitTestProviderConfiguration.UnitTestProvider, plan, ctx.IsOutline, testClass.Name, ctx.Method.Name);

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
