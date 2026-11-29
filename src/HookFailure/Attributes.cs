using Ohirok.CustomBindings;

namespace Ohirok.HookFailure
{
    /// <summary>The hook runs even when an earlier hook of its kind failed and the remaining hooks are stopped: a hook that
    /// must always run, such as closing the browser.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RunDespiteFailuresAttribute : Attribute;

    /// <summary>The hook runs only when the earlier hooks of its kind passed: a hook that depends on them, such as deleting
    /// an order after its customer was deleted.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class SkipAfterFailureAttribute : Attribute;

    /// <summary>
    /// Runs when a cleanup hook fails, before the hooks after it, and decides through <see cref="HookFailureContext"/>
    /// whether they still run and whether the test fails. Filters: tags (<c>@db</c>), the exception's type name
    /// (<c>ex:SqlException</c>), the hook type (<c>hook:AfterScenario</c>) and method (<c>method:Hooks.DeleteCustomer</c>).
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class OnHookFailureAttribute : CustomHookAttribute
    {
        internal const string EventKey = "HookFailure";

        public OnHookFailureAttribute(params string[] filters) : base(filters) { Event = EventKey; }
    }
}
