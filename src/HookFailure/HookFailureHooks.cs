using Ohirok.CustomBindings;
using Reqnroll.BoDi;

namespace Ohirok.HookFailure
{
    /// <summary>Runs the <see cref="OnHookFailureAttribute"/> hooks whose filters match a failure, through the SDK's
    /// <see cref="CustomHookRunner"/>.</summary>
    internal static class HookFailureHooks
    {
        public static Task RunAsync(HookFailureContext failure, IObjectContainer container)
            => CustomHookRunner.RunAsync(container.Resolve<ICustomBindingProvider>(), OnHookFailureAttribute.EventKey,
                container, failure, () => States(failure));

        private static string[] States(HookFailureContext failure)
        {
            var states = new List<string>();
            CustomHookStates.AddTags(states, failure.ScenarioContext?.ScenarioInfo.CombinedTags ?? failure.FeatureContext?.FeatureInfo.Tags, '@');
            CustomHookStates.AddException(states, failure.Exception);
            states.Add("hook:" + failure.HookType);
            states.Add("method:" + failure.Hook);
            return [.. states];
        }
    }
}
