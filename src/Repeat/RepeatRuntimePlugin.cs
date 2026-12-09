using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Repeat.RepeatRuntimePlugin))]

namespace Ohirok.Repeat
{
    /// <summary>Nothing is registered at run time: the gate is called by the generated code. The plugin only lets Reqnroll accept the assembly.</summary>
    public sealed class RepeatRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
        }
    }
}
