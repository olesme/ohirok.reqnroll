using Ohirok.CustomBindings;
using Reqnroll.BoDi;

namespace Ohirok.XFail.ReqnrollPlugin.Execution
{
    /// <summary>Runs the XFail hooks of an event through the SDK's <see cref="CustomHookRunner"/>.</summary>
    internal static class XFailHooksExecutor
    {
        public static Task ExecuteAsync(
            ICustomBindingProvider provider,
            XFailScenarioContext ctx,
            string eventKey,
            IObjectContainer container,
            string[] tags)
            => CustomHookRunner.RunAsync(provider, eventKey, container, ctx, () => BuildStates(ctx, tags));

        private static string[] BuildStates(XFailScenarioContext ctx, string[] scenarioTags)
        {
            var list = new List<string>(scenarioTags.Length * 2 + 20);
            CustomHookStates.AddTags(list, scenarioTags, '@');

            foreach (var t in scenarioTags)
            {
                var value = ExtractXFailTagValue(t);
                if (value != null)
                    list.Add(value);
            }

            list.Add(ctx.Passed ? "passed" : "failed");
            list.Add(ctx.Mode == XFailMode.XFail ? "xfail" : "afail");
            CustomHookStates.AddException(list, ctx.Exception);
            return [.. list];
        }

        private static string? ExtractXFailTagValue(string tag)
        {
            int sep = tag.IndexOf(':');
            if (sep < 0) return null;
            var prefix = tag.Substring(0, sep);
            if (EqIgnCase(prefix, "xfail") || EqIgnCase(prefix, "expectfail") || EqIgnCase(prefix, "expect-fail") ||
                EqIgnCase(prefix, "afail") || EqIgnCase(prefix, "allowfail") || EqIgnCase(prefix, "allow-fail"))
                return tag.Substring(sep + 1);
            return null;
        }

        private static bool EqIgnCase(string a, string b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if ((a[i] | 0x20) != (b[i] | 0x20)) return false;
            return true;
        }
    }
}
