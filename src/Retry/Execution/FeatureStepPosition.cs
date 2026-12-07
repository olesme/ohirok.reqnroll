using System;
using System.Reflection;
using Reqnroll;

namespace Ohirok.Retry.Execution
{
    /// <summary>
    /// Reqnroll tells which step of the feature an executed step is by a counter in <c>ScenarioInfo.PickleStepSequence</c>,
    /// which every execution advances. A block that runs again has to start counting where it started, or its steps are
    /// recorded in Cucumber messages as the ones that follow it.
    /// </summary>
    internal static class FeatureStepPosition
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static readonly PropertyInfo Sequence =
            typeof(ScenarioInfo).GetProperty("PickleStepSequence", Hidden) ?? throw Missing("ScenarioInfo.PickleStepSequence");

        private static readonly FieldInfo Counter =
            Sequence.PropertyType.GetField("_pickleStepCounter", Hidden) ?? throw Missing("PickleStepSequence._pickleStepCounter");

        /// <summary>Remembers the current place; the returned action goes back to it.</summary>
        public static Action Mark(ScenarioInfo scenario)
        {
            var sequence = Sequence.GetValue(scenario);
            if (sequence == null) return () => { };
            var place = Counter.GetValue(sequence);
            return () => Counter.SetValue(sequence, place);
        }

        private static MissingMemberException Missing(string member)
            => new MissingMemberException($"Reqnroll no longer has {member}; Ohirok.Retry needs an update.");
    }
}
