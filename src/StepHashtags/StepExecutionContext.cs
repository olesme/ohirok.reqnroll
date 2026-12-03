using System.Linq.Expressions;
using System.Reflection;
using Ohirok.PluginChains.Common;
using Reqnroll;

namespace Ohirok.StepHashtags.ReqnrollPlugin
{
    public class StepExecutionContext(ScenarioContext scenarioContext) : ReqnrollContext
    {
        private static readonly Action<ScenarioInfo, string[]> TagsSetter = CreateTagsSetter();

        private static Action<ScenarioInfo, string[]> CreateTagsSetter()
        {
            var prop = typeof(ScenarioInfo).GetProperty("CombinedTags", BindingFlags.Instance | BindingFlags.Public) ?? throw new InvalidOperationException("CombinedTags property not found");

            // Compiled expression for performance
            var param1 = Expression.Parameter(typeof(ScenarioInfo));
            var param2 = Expression.Parameter(typeof(string[]));
            var setterCall = Expression.Call(param1, prop.SetMethod, param2);
            return Expression.Lambda<Action<ScenarioInfo, string[]>>(setterCall, param1, param2).Compile();
        }

        public ScenarioContext ScenarioContext => scenarioContext;

        /// <summary>
        /// Gets step hashtags for the current step, or empty array if none.
        /// </summary>
        public string[] Hashtags
        {
            get => OfCall.Value ?? _current;
            internal set => _current = value;
        }
        private string[] _current = [];

        // The hashtags of a running step call. A step may still run, or be retried, after the engine has moved to the
        // next one; the step and everything around it go on reading its own.
        internal static readonly CallLocal<string[]> OfCall = new();
        private readonly string[] _originalTags = scenarioContext.ScenarioInfo.CombinedTags;
        private Exception? _error;
        public new Exception TestError
        {
            get => _error ?? scenarioContext.TestError;
            set => _error = value; 
        }

        public bool HasHashtag(string tag) =>
            Hashtags.Any(h => h.Equals(tag, StringComparison.OrdinalIgnoreCase));

        internal void Set(string[] hashtags)
        {
            var merged = _originalTags.Union(hashtags).ToArray();
            TagsSetter(scenarioContext.ScenarioInfo, merged);
            Hashtags = hashtags;

            // The StdOut echo of these hashtags is NOT written here: Set() runs (via the generation interceptor)
            // as the statement immediately before testRunner.Given/When/Then(...), i.e. before Reqnroll's formatter
            // pipeline has processed StepStartedEvent for this step. Any IReqnrollOutputHelper.WriteLine call made
            // this early throws inside Reqnroll's own (unawaited) event-processing pipeline - CurrentStep on an
            // empty step-tracker stack - and is silently lost. The echo is written from StepHashtagsRuntimePlugin's
            // own StepStartedEvent handler instead, which runs after that stack entry exists. The report itself
            // needs no such echo at all - it derives per-step hashtags by statically parsing the .feature file's
            // own comments (see Ohirok.Reporting.Core's StaticHashtagAssociator), never from runtime output.
        }

        internal void Reset()
        {
            TagsSetter(ScenarioContext.ScenarioInfo, _originalTags);
            Hashtags = [];
            base.Clear();
        }
    }
}
