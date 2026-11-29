using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Reqnroll.Bindings.Reflection;
using Reqnroll.BoDi;

namespace Ohirok.CustomBindings
{
    /// <summary>
    /// Runs the custom hooks of an event: those whose filters match, in order, each on an instance of its binding class
    /// from the container (registered there on first use), with the event's context object for a parameter of its type
    /// and the container's registrations for the others.
    /// </summary>
    public static class CustomHookRunner
    {
        private static readonly ConcurrentDictionary<MethodInfo, ParameterInfo[]> Parameters = new();
        private static readonly ConcurrentDictionary<MethodInfo, Func<object?, object?[], object?>> Invokers = new();
        private static readonly ConcurrentDictionary<Type, MethodInfo> RegisterMethods = new();
        private static readonly MethodInfo RegisterTypeAs = typeof(IObjectContainer).GetMethod(nameof(IObjectContainer.RegisterTypeAs))!;

        /// <summary>Runs the hooks registered for <paramref name="eventKey"/>.</summary>
        /// <param name="buildStates">The states the hooks' filters are matched against (see <see cref="FilterHelper"/>);
        /// called once, and only if a hook has filters. <see cref="CustomHookStates"/> builds the usual ones.</param>
        /// <param name="accept">An extra condition on a hook, checked before its filters (for example a property of the
        /// plugin's own attribute, in <see cref="CustomHook.SourceAttribute"/>).</param>
        public static async Task RunAsync<TContext>(
            ICustomBindingProvider provider,
            string eventKey,
            IObjectContainer container,
            TContext context,
            Func<string[]> buildStates,
            Func<CustomHook, bool>? accept = null)
        {
            string[]? states = null;
            foreach (var hook in provider.GetHooksForEvent(eventKey).ToList())
            {
                if (accept != null && !accept(hook)) continue;
                if (hook.Filters is { Length: > 0 })
                {
                    states ??= buildStates();
                    if (!FilterHelper.ShouldExecute(hook.Filters, states)) continue;
                }

                await InvokeAsync(hook, context, container);
            }
        }

        private static async Task InvokeAsync<TContext>(CustomHook hook, TContext context, IObjectContainer container)
        {
            var method = ((RuntimeBindingMethod)hook.Method).MethodInfo;
            var instance = method.IsStatic ? null : ResolveOrCreate(method.DeclaringType!, container);

            var parameters = Parameters.GetOrAdd(method, m => m.GetParameters());
            var args = new object?[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var type = parameters[i].ParameterType;
                args[i] = type == typeof(TContext) ? context
                    : container.IsRegistered(type) ? container.Resolve(type)
                    : type.IsValueType ? Activator.CreateInstance(type) : null;
            }

            if (Invokers.GetOrAdd(method, CreateInvoker)(instance, args) is Task task)
                await task;
        }

        private static object ResolveOrCreate(Type type, IObjectContainer container)
        {
            // Reqnroll's RegisterTypeAs<TType, TInterface>(string name = null) needs its optional name argument when it is
            // invoked reflectively; an empty argument array throws TargetParameterCountException.
            if (!container.IsRegistered(type))
                RegisterMethods.GetOrAdd(type, t => RegisterTypeAs.MakeGenericMethod(t, t)).Invoke(container, [null]);
            return container.Resolve(type);
        }

        private static Func<object?, object?[], object?> CreateInvoker(MethodInfo method)
        {
            var instanceParameter = Expression.Parameter(typeof(object), "instance");
            var argsParameter = Expression.Parameter(typeof(object[]), "args");
            var arguments = method.GetParameters()
                .Select((p, i) => (Expression)Expression.Convert(Expression.ArrayIndex(argsParameter, Expression.Constant(i)), p.ParameterType))
                .ToArray();

            Expression call = method.IsStatic
                ? Expression.Call(method, arguments)
                : Expression.Call(Expression.Convert(instanceParameter, method.DeclaringType!), method, arguments);
            if (method.ReturnType == typeof(void))
                call = Expression.Block(call, Expression.Constant(null));
            else if (method.ReturnType != typeof(object))
                call = Expression.Convert(call, typeof(object));

            return Expression.Lambda<Func<object?, object?[], object?>>(call, instanceParameter, argsParameter).Compile();
        }
    }

    /// <summary>The filter states the Ohirok plugins share, so a filter means the same in every plugin's hooks.</summary>
    public static class CustomHookStates
    {
        /// <summary>Each tag as written and with its prefix: <c>retry:2</c> and <c>@retry:2</c>.</summary>
        public static void AddTags(List<string> states, IEnumerable<string>? tags, char prefix)
        {
            foreach (var tag in tags ?? [])
            {
                states.Add(tag);
                states.Add(prefix + tag);
            }
        }

        /// <summary>The exception's type name, plain and as <c>threw:</c>, <c>exception:</c>, <c>ex:</c> and <c>error:</c>.</summary>
        public static void AddException(List<string> states, Exception? exception)
        {
            if (exception == null) return;
            var name = exception.GetType().Name;
            states.Add("threw:" + name);
            states.Add("exception:" + name);
            states.Add("ex:" + name);
            states.Add("error:" + name);
            states.Add(name);
        }
    }
}
