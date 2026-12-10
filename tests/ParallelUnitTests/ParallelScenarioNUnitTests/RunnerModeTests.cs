using NUnit.Framework;
using Ohirok.Parallel;

namespace ParallelScenarioNUnitTests;

public class RunnerModeTests
{
    static ParallelPlan Exclusive(ParallelSource source) => new(ParallelKind.Exclusive, 0, null, source);
    static ParallelPlan Max(int max, ParallelSource source = ParallelSource.Scenario) => new(ParallelKind.Max, max, null, source);
    static ParallelPlan Group(string name, int max) => new(ParallelKind.Group, max, name, ParallelSource.Scenario);

    static string[] Attributes(string provider, ParallelPlan plan, bool hasRows, string key = "Feature.Scenario")
        => RunnerMode.Express(provider, plan, hasRows, key.Split('.')[0], key.Split('.')[1]).Attributes
            .Select(a => $"{a.Target}:{a.Name}" + (a.Argument != null ? $"({a.Argument})" : ""))
            .ToArray();

    static string Error(string provider, ParallelPlan plan, bool hasRows)
        => Assert.Throws<InvalidOperationException>(() => RunnerMode.Express(provider, plan, hasRows, "Feature", "Scenario"))!.Message;

    // The default limit

    [TestCase("nunit", 3)]
    [TestCase("mstest", 1)]
    [TestCase("xunit3", 1)]
    public void A_default_limit_the_provider_cannot_express_is_an_error_naming_the_setting(string provider, int max)
        => Assert.That(Error(provider, Max(max, ParallelSource.Configuration), true),
            Does.Contain("parallel.defaultMax").And.Contain("gate").And.Not.Contain("@"));

    [TestCase("nunit")]
    [TestCase("mstest")]
    [TestCase("xunit3")]
    [TestCase("tunit")]
    public void A_default_limit_leaves_a_scenario_without_rows_alone(string provider)
        => Assert.That(Attributes(provider, Max(3, ParallelSource.Configuration), false), Is.Empty);

    // NUnit

    [Test]
    public void NUnit_an_exclusive_plain_scenario_is_a_non_parallelizable_method()
        => Assert.That(Attributes("nunit", Exclusive(ParallelSource.Scenario), false),
            Is.EqualTo(new[] { "Method:NUnit.Framework.NonParallelizableAttribute" }));

    [Test]
    public void NUnit_an_exclusive_feature_is_a_non_parallelizable_class_even_with_rows()
        => Assert.That(Attributes("nunit", Exclusive(ParallelSource.Feature), true),
            Is.EqualTo(new[] { "Class:NUnit.Framework.NonParallelizableAttribute" }));

    [Test]
    public void NUnit_an_exclusive_scenario_with_rows_cannot_be_expressed_below_the_feature()
        => Assert.That(Error("nunit", Exclusive(ParallelSource.Scenario), true),
            Does.Contain("NUnit").And.Contain("Feature").And.Not.Contain("gate"));

    [Test]
    public void NUnit_sequential_rows_are_a_non_parallelizable_method()
        => Assert.That(Attributes("nunit", Max(1), true), Is.EqualTo(new[] { "Method:NUnit.Framework.NonParallelizableAttribute" }));

    [Test]
    public void NUnit_a_limit_on_a_scenario_without_rows_needs_nothing()
        => Assert.That(Attributes("nunit", Max(1), false), Is.Empty);

    [Test]
    public void NUnit_a_limit_above_one_and_groups_point_to_the_gate()
    {
        Assert.That(Error("nunit", Max(3), true), Does.Contain("NUnit").And.Contain("\"mode\": \"gate\""));
        Assert.That(Error("nunit", Group("db", 1), false), Does.Contain("NUnit").And.Contain("\"mode\": \"gate\""));
    }

    // MSTest

    [Test]
    public void MSTest_an_exclusive_scenario_is_a_do_not_parallelize_method_and_a_feature_a_class()
    {
        Assert.That(Attributes("mstest", Exclusive(ParallelSource.Scenario), true),
            Is.EqualTo(new[] { "Method:Microsoft.VisualStudio.TestTools.UnitTesting.DoNotParallelizeAttribute" }));
        Assert.That(Attributes("mstest4", Exclusive(ParallelSource.Feature), false),
            Is.EqualTo(new[] { "Class:Microsoft.VisualStudio.TestTools.UnitTesting.DoNotParallelizeAttribute" }));
    }

    [Test]
    public void MSTest_sequential_rows_cannot_be_expressed_and_the_hint_names_exclusive_and_the_gate()
        => Assert.That(Error("mstest", Max(1), true),
            Does.Contain("MSTest").And.Contain("@exclusive").And.Contain("\"mode\": \"gate\""));

    [Test]
    public void MSTest_a_limit_on_a_scenario_without_rows_needs_nothing()
        => Assert.That(Attributes("mstest", Max(3), false), Is.Empty);

    [Test]
    public void MSTest_groups_point_to_the_gate()
        => Assert.That(Error("mstest", Group("db", 1), false), Does.Contain("MSTest").And.Contain("\"mode\": \"gate\""));

    // xUnit

    [Test]
    public void XUnit_an_exclusive_feature_is_a_collection_with_a_generated_definition()
    {
        var expression = RunnerMode.Express("xunit3", Exclusive(ParallelSource.Feature), true, "Feature", "Scenario");

        Assert.Multiple(() =>
        {
            Assert.That(expression.Attributes.Select(a => $"{a.Target}:{a.Name}"), Is.EqualTo(new[] { "Class:Xunit.CollectionAttribute" }));
            Assert.That(expression.Attributes[0].Argument, Is.EqualTo("Ohirok.Exclusive.Feature"));
            Assert.That(expression.ExclusiveCollection, Is.True);
        });
    }

    [Test]
    public void XUnit_an_exclusive_scenario_cannot_be_expressed_below_the_feature()
        => Assert.That(Error("xunit", Exclusive(ParallelSource.Scenario), false),
            Does.Contain("xUnit").And.Contain("Feature").And.Not.Contain("gate"));

    [Test]
    public void XUnit_sequential_rows_and_groups_point_to_the_gate_and_a_plain_limit_needs_nothing()
    {
        Assert.That(Error("xunit", Max(1), true), Does.Contain("xUnit").And.Contain("\"mode\": \"gate\""));
        Assert.That(Error("xunit", Group("db", 2), false), Does.Contain("xUnit").And.Contain("\"mode\": \"gate\""));
        Assert.That(Attributes("xunit", Max(1), false), Is.Empty);
    }

    // TUnit

    [Test]
    public void TUnit_exclusive_is_not_in_parallel_on_the_method_or_the_class()
    {
        Assert.That(Attributes("tunit", Exclusive(ParallelSource.Scenario), true), Is.EqualTo(new[] { "Method:TUnit.Core.NotInParallelAttribute" }));
        Assert.That(Attributes("tunit", Exclusive(ParallelSource.Feature), false), Is.EqualTo(new[] { "Class:TUnit.Core.NotInParallelAttribute" }));
    }

    [Test]
    public void TUnit_sequential_rows_are_not_in_parallel_under_a_key_of_their_own()
        => Assert.That(Attributes("tunit", Max(1), true, "Cart.Checkout"),
            Is.EqualTo(new[] { "Method:TUnit.Core.NotInParallelAttribute(scenario:Cart.Checkout)" }));

    [Test]
    public void TUnit_a_limit_above_one_on_rows_uses_a_limiter_of_the_scenario()
    {
        var expression = RunnerMode.Express("tunit", Max(3), true, "Cart", "Checkout");

        Assert.Multiple(() =>
        {
            Assert.That(expression.Attributes.Single().Name, Is.EqualTo("TUnit.Core.ParallelLimiterAttribute"));
            Assert.That(expression.Attributes.Single().TypeArgument, Is.EqualTo("Ohirok_Limit_Cart_Checkout"));
            Assert.That(expression.ScenarioLimiter!.Name, Is.EqualTo("Ohirok_Limit_Cart_Checkout"));
            Assert.That(expression.ScenarioLimiter.Limit, Is.EqualTo(3));
        });
    }

    [Test]
    public void TUnit_a_group_of_one_is_a_shared_key_and_a_larger_group_uses_the_generated_limiter()
    {
        Assert.That(Attributes("tunit", Group("db", 1), false), Is.EqualTo(new[] { "Method:TUnit.Core.NotInParallelAttribute(group:db)" }));

        var attribute = RunnerMode.Express("tunit", Group("ui", 3), false, "Feature", "Scenario").Attributes.Single();
        Assert.That(attribute.Name, Is.EqualTo("TUnit.Core.ParallelLimiterAttribute"));
        Assert.That(attribute.TypeArgument, Is.EqualTo("global::Ohirok.Parallel.Generated.GroupLimit_ui"));
    }

    // Any other provider

    [Test]
    public void An_unknown_provider_cannot_express_any_plan()
    {
        Assert.That(Error("custom", Exclusive(ParallelSource.Feature), false), Does.Contain("this test provider").And.Not.Contain("gate"));
        Assert.That(Error(null!, Max(1), true), Does.Contain("this test provider").And.Contain("\"mode\": \"gate\""));
    }
}
