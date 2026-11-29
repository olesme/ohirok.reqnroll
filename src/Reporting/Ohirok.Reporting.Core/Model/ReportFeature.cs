namespace Ohirok.Reporting.Model
{
    public class ReportFeature
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public string Uri { get; set; } = "";
        public List<string> Tags { get; set; } = [];

        /// <summary>Full text of the .feature-file comment line(s) immediately preceding the Feature header - see StaticHashtagAssociator.</summary>
        public string? Comment { get; set; }

        /// <summary>Steps only, no status - a Background has no independent pass/fail (Gherkin model).</summary>
        public List<ReportStep> Background { get; set; } = [];
        public string? BackgroundName { get; set; }
        public string? BackgroundDescription { get; set; }
        public List<ReportRule> Rules { get; set; } = [];
        public List<ReportScenario> Scenarios { get; set; } = [];
        public List<ReportScenarioOutline> ScenarioOutlines { get; set; } = [];

        /// <summary>The feature's BeforeFeature/AfterFeature hook executions, passed or failed.</summary>
        public List<ReportHook> Hooks { get; set; } = [];
    }
}
