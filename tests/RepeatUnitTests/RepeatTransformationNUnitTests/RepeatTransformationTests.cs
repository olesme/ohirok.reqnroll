using System.Globalization;
using Gherkin.Ast;
using NUnit.Framework;
using Ohirok.Repeat;
using Reqnroll.Parser;

namespace RepeatTransformationNUnitTests;

public class RepeatTransformationTests
{
    static ReqnrollDocument Parse(string feature)
        => new ReqnrollGherkinParser(new CultureInfo("en-US"))
            .Parse(new StringReader(feature), new ReqnrollDocumentLocation("Sample.feature"));

    static ReqnrollDocument Transform(string feature) => new RepeatTransformation().Transform(Parse(feature));

    static string Row(TableRow row) => string.Join(",", row.Cells.Select(c => c.Value));

    [Test]
    public void Without_a_repeat_tag_the_document_is_returned_as_is()
    {
        var document = Parse("Feature: F\n@issue:12\nScenario: S\n  Given a step\n");

        Assert.That(new RepeatTransformation().Transform(document), Is.SameAs(document));
    }

    [Test]
    public void A_scenario_becomes_an_outline_with_one_examples_block_per_run()
    {
        var scenario = Transform("Feature: F\n@smoke @repeat:3\nScenario: S\n  Given a step\n").ReqnrollFeature.Children.Single();

        Assert.That(scenario, Is.InstanceOf<ScenarioOutline>());
        var outline = (ScenarioOutline)scenario;
        Assert.Multiple(() =>
        {
            Assert.That(outline.Tags.Select(t => t.Name), Is.EqualTo(new[] { "@smoke" }), "the repeat tag is consumed");
            Assert.That(outline.Examples.Select(e => e.Name), Is.EqualTo(new[] { "Repeat: 1 of 3", "Repeat: 2 of 3", "Repeat: 3 of 3" }));
            Assert.That(outline.Examples.Select(e => e.Tags.Single().Name), Is.All.EqualTo("@repeat:3"));
            Assert.That(outline.Examples.Select(e => Row(e.TableBody.Single())), Is.EqualTo(new[] { "1", "2", "3" }));
        });
    }

    [Test]
    public void An_outline_repeats_each_examples_block_per_run_with_the_column_added()
    {
        var document = Transform("Feature: F\n@repeat:2\nScenario Outline: S\n  Given a step <n>\n\n  @rows\n  Examples: Rows\n    | n |\n    | 1 |\n    | 2 |\n");

        var outline = (Scenario)document.ReqnrollFeature.Children.Single();
        var first = outline.Examples.First();
        Assert.Multiple(() =>
        {
            Assert.That(outline.Examples.Select(e => e.Name), Is.EqualTo(new[] { "Rows (Repeat: 1 of 2)", "Rows (Repeat: 2 of 2)" }));
            Assert.That(first.Tags.Select(t => t.Name), Is.EqualTo(new[] { "@rows", "@repeat:2" }));
            Assert.That(Row(first.TableHeader), Is.EqualTo("n,Repeat"));
            Assert.That(first.TableBody.Select(Row), Is.EqualTo(new[] { "1,1", "2,1" }));
        });
    }

    [Test]
    public void A_block_with_its_own_repeat_column_is_left_alone()
    {
        var document = Transform("Feature: F\n@repeat:2\nScenario Outline: S\n  Given a step <Repeat>\n\n  Examples:\n    | Repeat |\n    | 7 |\n");

        var outline = (Scenario)document.ReqnrollFeature.Children.Single();
        Assert.That(outline.Examples.Single().TableBody.Select(Row), Is.EqualTo(new[] { "7" }));
    }

    [Test]
    public void The_most_specific_level_wins_and_the_others_are_inherited()
    {
        var document = Transform("@repeat:2\nFeature: F\n\n  Scenario: A\n    Given a step\n\n  @repeat:4\n  Scenario: B\n    Given a step\n\n  @repeat:3\n  Rule: R\n    Scenario: C\n      Given a step\n");

        var feature = document.ReqnrollFeature;
        var a = (Scenario)feature.Children.OfType<Scenario>().First(s => s.Name == "A");
        var b = (Scenario)feature.Children.OfType<Scenario>().First(s => s.Name == "B");
        var c = (Scenario)feature.Children.OfType<Rule>().Single().Children.OfType<Scenario>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(feature.Tags, Is.Empty);
            Assert.That(a.Examples.Count(), Is.EqualTo(2), "from the feature");
            Assert.That(b.Examples.Count(), Is.EqualTo(4), "its own tag replaces the feature's");
            Assert.That(c.Examples.Count(), Is.EqualTo(3), "the rule replaces the feature");
            Assert.That(feature.Children.OfType<Rule>().Single().Tags, Is.Empty);
        });
    }

    [TestCase("@repeat:")]
    [TestCase("@repeat:0")]
    [TestCase("@repeat:many")]
    [TestCase("@repeat:2:sequential")]
    public void A_repeat_tag_without_a_positive_number_fails_with_its_location(string tag)
    {
        var document = Parse($"Feature: F\n\n{tag}\nScenario: S\n  Given a step\n");

        var ex = Assert.Throws<SemanticParserException>(() => new RepeatTransformation().Transform(document));
        Assert.Multiple(() =>
        {
            Assert.That(ex!.Message, Does.Contain(tag));
            Assert.That(ex.Location?.Line, Is.EqualTo(3));
        });
    }

    [TestCase(2)]
    [TestCase(5)]
    public void A_repeat_tag_without_a_number_runs_the_default_count(int defaultCount)
    {
        var document = Parse("Feature: F\n\n@repeat\nScenario: S\n  Given a step\n");

        var feature = new RepeatTransformation(defaultCount).Transform(document).ReqnrollFeature;

        Assert.That(((Scenario)feature.Children.Single()).Examples.Count(), Is.EqualTo(defaultCount));
    }

    [Test]
    public void A_bare_repeat_tag_runs_twice_when_no_default_is_given()
    {
        var document = Parse("Feature: F\n\n@repeat\nScenario: S\n  Given a step\n");

        var feature = new RepeatTransformation().Transform(document).ReqnrollFeature;

        Assert.That(((Scenario)feature.Children.Single()).Examples.Count(), Is.EqualTo(2));
    }

    [Test]
    public void Two_repeat_tags_on_one_level_fail()
    {
        var document = Parse("Feature: F\n@repeat:2 @repeat:3\nScenario: S\n  Given a step\n");

        Assert.Throws<SemanticParserException>(() => new RepeatTransformation().Transform(document));
    }
}
