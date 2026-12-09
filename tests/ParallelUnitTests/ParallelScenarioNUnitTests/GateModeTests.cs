using NUnit.Framework;
using Ohirok.Parallel;

namespace ParallelScenarioNUnitTests;

public class GateModeTests
{
    static ParallelPlan Max(int max) => new(ParallelKind.Max, max, null, ParallelSource.Scenario);
    static ParallelPlan Group(string name, int max, ParallelSource source = ParallelSource.Scenario) => new(ParallelKind.Group, max, name, source);
    static ParallelPlan Exclusive => new(ParallelKind.Exclusive, 0, null, ParallelSource.Scenario);

    [Test]
    public void A_limit_on_the_rows_of_a_scenario_gives_a_gate_of_the_scenario()
    {
        var gate = GateMode.Express(Max(2), true, "Cart", "Checkout")!;

        Assert.Multiple(() =>
        {
            Assert.That(gate.Key, Is.EqualTo("scenario:Cart.Checkout"));
            Assert.That(gate.Limit, Is.EqualTo(2));
        });
    }

    [Test]
    public void A_limit_on_a_scenario_without_rows_needs_no_gate()
        => Assert.That(GateMode.Express(Max(1), false, "Cart", "Checkout"), Is.Null);

    [Test]
    public void A_group_gives_a_gate_shared_by_all_its_scenarios_with_or_without_rows()
    {
        foreach (var hasRows in new[] { true, false })
        {
            var gate = GateMode.Express(Group("db", 1), hasRows, "Cart", "Checkout")!;
            Assert.That(gate.Key, Is.EqualTo("group:db"));
            Assert.That(gate.Limit, Is.EqualTo(1));
        }
    }

    [Test]
    public void The_default_group_is_a_group_like_any_other()
        => Assert.That(GateMode.Express(Group(ParallelSection.DefaultGroup, 4, ParallelSource.Configuration), false, "A", "B")!.Key,
            Is.EqualTo("group:default"));

    [Test]
    public void Exclusive_cannot_be_carried_out_by_a_gate_and_the_hint_names_the_runner_mode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GateMode.Express(Exclusive, false, "Cart", "Checkout"))!;

        Assert.That(ex.Message, Does.Contain("@exclusive").And.Contain("\"mode\": \"runner\""));
    }
}
