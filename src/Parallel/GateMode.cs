namespace Ohirok.Parallel
{
    /// <summary>A gate to put around the generated test: tests with the same key share its <see cref="Limit"/> places.</summary>
    public sealed class GatePlan
    {
        public GatePlan(string key, int limit)
        {
            Key = key;
            Limit = limit;
        }

        public string Key { get; }
        public int Limit { get; }
    }

    /// <summary>
    /// Carries a plan out at run time: the generated test waits for a free place in the gate of its scenario or of its
    /// group. A gate holds tests back; it cannot keep every other test away, so <c>@exclusive</c> is not carried out.
    /// </summary>
    public static class GateMode
    {
        /// <summary>The gate for a plan, or null when nothing needs holding back.</summary>
        public static GatePlan? Express(ParallelPlan plan, bool hasRows, string feature, string scenario)
        {
            switch (plan.Kind)
            {
                case ParallelKind.Exclusive:
                    throw new InvalidOperationException(
                        "@exclusive cannot be carried out by a gate, which holds back the tests that ask for it and cannot keep the others away. " +
                        "Use \"parallel\": { \"mode\": \"runner\" }.");
                case ParallelKind.Max:
                    // The runs of a scenario without rows are a single test.
                    return hasRows ? new GatePlan($"scenario:{feature}.{scenario}", plan.Max) : null;
                default:
                    return new GatePlan($"group:{plan.Group}", plan.Max);
            }
        }
    }
}
