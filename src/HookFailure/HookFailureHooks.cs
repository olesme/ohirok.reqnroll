using System.Collections.Concurrent;
using System.Reflection;
using Ohirok.CustomBindings;
using Reqnroll.Bindings.Reflection;
using Reqnroll.BoDi;

namespace Ohirok.HookFailure
{
    /// <summary>Runs the <see cref="OnHookFailureAttribute"/> hooks whose filters match a failure, in order.</summary>
    internal static class HookFailureHooks
    {
        private static readonly ConcurrentDictionary<Type, MethodInfo> RegisterMethods = new();
        private static readonly MethodInfo RegisterTypeAs = typeof(IObjectContainer).GetMethod(nameof(IObjectContainer.RegisterTypeAs))!;

        public static async Task RunAsync(HookFailureContext failure, IObjectContainer container)
        {
            var provider = container.Resolve<ICustomBindingProvider>();
            var hooks = provider.GetHooksForEvent(OnHookFailureAttribute.EventKey).ToList();
            if (hooks.Count == 0) return;

            var states = States(failure);
            foreach (var hook in hooks)
            {
                if (hook.Filters is { Length: > 0 } && !FilterHelper.ShouldExecute(hook.Filters, states)) continue;

                var method = ((RuntimeBindingMethod)hook.Method).MethodInfo;
                var instance = method.IsStatic ? null : Resolve(method.DeclaringType!, container);
                var args = method.GetParameters()
                    .Select(p => p.ParameterType == typeof(HookFailureContext) ? failure : container.Resolve(p.ParameterType))
                    .ToArray();
                if (method.Invoke(instance, args) is Task task) await task;
            }
        }

        private static string[] States(HookFailureContext failure)
        {
            var states = new List<string>();
            var tags = failure.ScenarioContext?.ScenarioInfo.CombinedTags ?? failure.FeatureContext?.FeatureInfo.Tags ?? [];
            foreach (var tag in tags)
            {
                states.Add(tag);
                states.Add("@" + tag);
            }

            var exception = failure.Exception.GetType().Name;
            states.Add("ex:" + exception);
            states.Add("exception:" + exception);
            states.Add(exception);
            states.Add("hook:" + failure.HookType);
            states.Add("method:" + failure.Hook);
            return [.. states];
        }

        private static object Resolve(Type type, IObjectContainer container)
        {
            if (!container.IsRegistered(type))
                RegisterMethods.GetOrAdd(type, t => RegisterTypeAs.MakeGenericMethod(t, t)).Invoke(container, [null]);
            return container.Resolve(type);
        }
    }
}
