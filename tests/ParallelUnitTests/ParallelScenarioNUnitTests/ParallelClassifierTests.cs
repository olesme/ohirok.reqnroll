using NUnit.Framework;
using Ohirok.Parallel;

namespace ParallelScenarioNUnitTests;

public class ParallelClassifierTests
{
    static ParallelClassifier Classifier(Action<ParallelSection>? configure = null)
    {
        var section = new ParallelSection { Groups = new() { ["db"] = 1, ["ui"] = 3 } };
        configure?.Invoke(section);
        return new ParallelClassifier(section);
    }

    static string[] Tags(params string[] tags) => tags;

    [Test]
    public void A_scenario_without_any_rule_or_tag_has_no_plan()
        => Assert.That(Classifier().Classify(Tags("smoke"), [], []), Is.Null);

    [Test]
    public void An_explicit_tag_on_the_scenario_is_the_plan()
    {
        var plan = Classifier().Classify(Tags("smoke", "parallel:max:2"), [], [])!;
        Assert.Multiple(() =>
        {
            Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Max));
            Assert.That(plan.Max, Is.EqualTo(2));
        });
    }

    [Test]
    public void The_most_specific_level_wins()
    {
        var plan = Classifier().Classify(Tags("sequential"), Tags("exclusive"), Tags("parallel:max:5"))!;
        Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Max));
        Assert.That(plan.Max, Is.EqualTo(1));

        plan = Classifier().Classify([], Tags("exclusive"), Tags("sequential"))!;
        Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Exclusive));

        plan = Classifier().Classify([], [], Tags("sequential"))!;
        Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Max));
    }

    [Test]
    public void The_plan_says_where_it_came_from()
    {
        var classifier = Classifier(s => { s.DefaultMax = 2; s.Rules = new() { ["ui"] = ["^ui$"] }; });

        Assert.Multiple(() =>
        {
            Assert.That(classifier.Classify(Tags("exclusive"), [], [])!.Source, Is.EqualTo(ParallelSource.Scenario));
            Assert.That(classifier.Classify([], Tags("exclusive"), [])!.Source, Is.EqualTo(ParallelSource.Rule));
            Assert.That(classifier.Classify([], [], Tags("exclusive"))!.Source, Is.EqualTo(ParallelSource.Feature));
            Assert.That(classifier.Classify(Tags("ui"), [], [])!.Source, Is.EqualTo(ParallelSource.Configuration));
            Assert.That(classifier.Classify(Tags("smoke"), [], [])!.Source, Is.EqualTo(ParallelSource.Configuration));
        });
    }

    [Test]
    public void A_group_tag_takes_the_limit_from_the_configuration()
    {
        var plan = Classifier().Classify(Tags("parallel:group:ui"), [], [])!;
        Assert.Multiple(() =>
        {
            Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Group));
            Assert.That(plan.Group, Is.EqualTo("ui"));
            Assert.That(plan.Max, Is.EqualTo(3));
        });
    }

    [Test]
    public void A_group_missing_from_the_configuration_is_an_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier().Classify(Tags("parallel:group:cache"), [], []));
        Assert.That(ex!.Message, Does.Contain("cache").And.Contain("parallel.groups"));
    }

    [Test]
    public void Two_parallelism_tags_on_one_level_are_an_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier().Classify(Tags("sequential", "exclusive"), [], []));
        Assert.That(ex!.Message, Does.Contain("one level"));
    }

    [Test]
    public void An_invalid_tag_is_an_error_with_its_text()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier().Classify(Tags("parallel:max:0"), [], []));
        Assert.That(ex!.Message, Does.Contain("parallelism tag"));
    }

    [Test]
    public void A_rule_puts_scenarios_with_a_matching_tag_into_a_group()
    {
        var classifier = Classifier(s => s.Rules = new() { ["ui"] = ["^ui$", "^browser:"] });

        var plan = classifier.Classify(Tags("smoke", "browser:chrome"), [], [])!;

        Assert.Multiple(() =>
        {
            Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Group));
            Assert.That(plan.Group, Is.EqualTo("ui"));
            Assert.That(plan.Max, Is.EqualTo(3));
        });
    }

    [Test]
    public void A_scenario_that_two_rules_match_is_an_error_naming_both_groups()
    {
        var classifier = Classifier(s => s.Rules = new() { ["ui"] = ["^ui$"], ["db"] = ["^database$"] });

        var ex = Assert.Throws<InvalidOperationException>(() => classifier.Classify(Tags("ui", "database"), [], []));

        Assert.That(ex!.Message, Does.Contain("ui").And.Contain("db").And.Contain("parallel.rules"));
    }

    [Test]
    public void Two_matching_patterns_of_one_group_are_not_a_conflict()
    {
        var classifier = Classifier(s => s.Rules = new() { ["ui"] = ["^ui$", "^browser:"] });

        Assert.That(classifier.Classify(Tags("ui", "browser:chrome"), [], [])!.Group, Is.EqualTo("ui"));
    }

    [Test]
    public void A_rule_also_matches_the_tags_of_the_rule_and_the_feature()
    {
        var classifier = Classifier(s => s.Rules = new() { ["db"] = ["^database$"] });

        Assert.That(classifier.Classify([], Tags("database"), [])!.Group, Is.EqualTo("db"));
        Assert.That(classifier.Classify([], [], Tags("Database"))!.Group, Is.EqualTo("db"));
    }

    [Test]
    public void An_explicit_tag_beats_a_rule()
    {
        var classifier = Classifier(s => s.Rules = new() { ["ui"] = ["^ui$"] });

        var plan = classifier.Classify(Tags("ui", "exclusive"), [], [])!;

        Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Exclusive));
    }

    [Test]
    public void A_rule_for_a_group_missing_from_the_configuration_is_an_error()
    {
        Assert.Throws<InvalidOperationException>(() => Classifier(s => s.Rules = new() { ["cache"] = ["^cache$"] }));
    }

    [Test]
    public void An_invalid_pattern_names_the_pattern_and_its_group()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier(s => s.Rules = new() { ["ui"] = ["("] }));
        Assert.That(ex!.Message, Does.Contain("(").And.Contain("ui"));
    }

    [Test]
    public void The_default_limit_is_the_limit_of_each_scenario_without_a_plan()
    {
        var classifier = Classifier(s => s.DefaultMax = 2);

        var plan = classifier.Classify(Tags("smoke"), [], [])!;

        Assert.Multiple(() =>
        {
            Assert.That(plan.Kind, Is.EqualTo(ParallelKind.Max));
            Assert.That(plan.Group, Is.Null);
            Assert.That(plan.Source, Is.EqualTo(ParallelSource.Configuration));
            Assert.That(plan.Max, Is.EqualTo(2));
        });
    }

    [Test]
    public void The_default_limit_does_not_override_a_rule_or_a_tag()
    {
        var classifier = Classifier(s => { s.DefaultMax = 2; s.Rules = new() { ["ui"] = ["^ui$"] }; });

        Assert.That(classifier.Classify(Tags("ui"), [], [])!.Group, Is.EqualTo("ui"));
        Assert.That(classifier.Classify(Tags("exclusive"), [], [])!.Kind, Is.EqualTo(ParallelKind.Exclusive));
    }

    [Test]
    public void Group_names_that_differ_only_in_dash_and_underscore_are_an_error()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier(s => s.Groups = new() { ["a-b"] = 1, ["a_b"] = 2 }));
        Assert.That(ex!.Message, Does.Contain("a-b").And.Contain("a_b"));
    }

    [TestCase("two words")]
    [TestCase("")]
    [TestCase("ui!")]
    public void A_group_name_with_other_characters_than_letters_digits_dash_and_underscore_is_an_error(string name)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Classifier(s => s.Groups = new() { [name] = 1 }));
        Assert.That(ex!.Message, Does.Contain("parallel.groups"));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void A_group_limit_below_one_is_an_error(int limit)
    {
        Assert.Throws<InvalidOperationException>(() => Classifier(s => s.Groups = new() { ["db"] = limit }));
    }
}
