using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;
using Ohirok.Parallel.SourceGenerator;

namespace ParallelScenarioNUnitTests;

public class GroupLimitGeneratorTests
{
    const string TUnitStub = "namespace TUnit.Core.Interfaces { public interface IParallelLimit { int Limit { get; } } }";

    sealed class Text(string path, string content) : AdditionalText
    {
        public override string Path => path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
    }

    static (string[] Sources, ImmutableArray<Diagnostic> Errors) Run(string? config, bool withTUnit, string configPath = "C:/project/reqnroll.json")
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .ToArray();
        var compilation = CSharpCompilation.Create("Tests",
            [CSharpSyntaxTree.ParseText(withTUnit ? TUnitStub : "class C {}")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new GroupLimitGenerator().AsSourceGenerator()],
            additionalTexts: config == null ? [] : [new Text(configPath, config)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);

        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToImmutableArray();
        var sources = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).ToArray();
        return (sources, errors);
    }

    [Test]
    public void A_group_with_a_limit_above_one_gets_a_limiter_type()
    {
        var (sources, errors) = Run("""{ "parallel": { "groups": { "db": 1, "ui": 3 } } }""", withTUnit: true);

        Assert.Multiple(() =>
        {
            Assert.That(errors, Is.Empty);
            Assert.That(sources, Has.Length.EqualTo(1));
            Assert.That(sources[0], Does.Contain("class GroupLimit_ui").And.Contain("global::TUnit.Core.Interfaces.IParallelLimit").And.Contain("=> 3;"));
            Assert.That(sources[0], Does.Not.Contain("GroupLimit_db"));
            Assert.That(sources[0], Does.Contain("namespace Ohirok.Parallel.Generated"));
        });
    }

    [Test]
    public void The_type_name_matches_the_one_the_runner_mode_puts_in_the_attribute()
    {
        var (sources, _) = Run("""{ "parallel": { "groups": { "browser-tests": 2 } } }""", withTUnit: true);

        Assert.That(RunnerModeName("browser-tests"), Is.EqualTo("global::Ohirok.Parallel.Generated.GroupLimit_browser_tests"));
        Assert.That(sources[0], Does.Contain("class GroupLimit_browser_tests"));
    }

    static string RunnerModeName(string group) => Ohirok.Parallel.RunnerMode.GroupLimiterType(group);

    [Test]
    public void Nothing_is_generated_without_TUnit()
        => Assert.That(Run("""{ "parallel": { "groups": { "ui": 3 } } }""", withTUnit: false).Sources, Is.Empty);

    [Test]
    public void Nothing_is_generated_without_the_configuration_or_groups()
    {
        Assert.That(Run(null, withTUnit: true).Sources, Is.Empty);
        Assert.That(Run("""{ "bindingAssemblies": [] }""", withTUnit: true).Sources, Is.Empty);
        Assert.That(Run("""{ "parallel": { "mode": "gate" } }""", withTUnit: true).Sources, Is.Empty);
        Assert.That(Run("""{ "parallel": { "groups": { "db": 1 } } }""", withTUnit: true).Sources, Is.Empty);
    }

    [Test]
    public void Only_the_reqnroll_json_is_read()
        => Assert.That(Run("""{ "parallel": { "groups": { "ui": 3 } } }""", withTUnit: true, configPath: "C:/project/other.json").Sources, Is.Empty);

    [Test]
    public void Comments_and_trailing_commas_are_accepted()
    {
        var config = """
            {
              // the groups
              "parallel": {
                "mode": "runner", /* not used here */
                "groups": { "ui": 4, },
              },
            }
            """;

        var (sources, errors) = Run(config, withTUnit: true);

        Assert.That(errors, Is.Empty);
        Assert.That(sources.Single(), Does.Contain("GroupLimit_ui").And.Contain("=> 4;"));
    }

    [Test]
    public void A_configuration_that_is_not_json_generates_nothing_and_does_not_fail_the_build()
    {
        var (sources, errors) = Run("{ not json", withTUnit: true);

        Assert.That(sources, Is.Empty);
        Assert.That(errors, Is.Empty);
    }
}
