using Ohirok.CustomBindings;

namespace Ohirok.Parallel
{
    internal static class ParallelHookEvents
    {
        public const string Before = "parallel.before";
        public const string After = "parallel.after";
    }

    /// <summary>
    /// Runs before a parallel step's binding really runs (Reqnroll's [BeforeStep] ran when the step was queued).
    /// Parameters: <see cref="ParallelStepContext"/> and anything from the scenario container. Filters: tags and, after the
    /// step, the exception.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class BeforeParallelStepAttribute : CustomHookAttribute
    {
        public BeforeParallelStepAttribute(params string[] filters) : base(filters) { Event = ParallelHookEvents.Before; }
    }

    /// <summary>Runs after a parallel step's binding finished; the context has its duration and error.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class AfterParallelStepAttribute : CustomHookAttribute
    {
        public AfterParallelStepAttribute(params string[] filters) : base(filters) { Event = ParallelHookEvents.After; }
    }
}