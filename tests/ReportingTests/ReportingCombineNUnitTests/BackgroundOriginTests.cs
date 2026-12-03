using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.Reporting.Merging;
using Reqnroll.Formatters.PayloadProcessing;

namespace Ohirok.Reporting.Combine.Tests
{
    /// <summary>The report groups a scenario's steps by where they are written, so each step carries its Background.</summary>
    [TestFixture]
    public class BackgroundOriginTests
    {
        [Test]
        public void StepsRunFromABackground_SayWhichOne()
        {
            var path = Path.Combine(Path.GetTempPath(), "ohirok-background-" + Guid.NewGuid().ToString("n") + ".ndjson");
            try
            {
                File.WriteAllLines(path, Envelopes().Select(NdjsonSerializer.Serialize));
                var root = ReportRunCombiner.Combine([("run", new List<string> { path })]).Project.Runs[0].Root;
                var scenario = root.Subfolders.Single().Features.Single().Rules.Single().Scenarios.Single();

                Assert.That(scenario.Steps.Select(s => (s.Text, s.Background)),
                    Is.EqualTo(new[] { ("of the feature", "feature"), ("of the rule", "rule"), ("of the scenario", (string?)null) }));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static IEnumerable<Envelope> Envelopes()
        {
            const string uri = "Features/Origins.feature";
            string[] ids = ["feature", "rule", "scenario"];
            var zero = new Timestamp(0, 0);
            var at = new Location(1, null);
            Step Step(string id) => new(at, "Given ", StepKeywordType.CONTEXT, "of the " + id, null, null, "step-" + id);

            var rule = new Rule(at, [], "Rule", "A rule", "",
            [
                new RuleChild(new Background(at, "Background", "", "", [Step("rule")], "bg-rule"), null),
                new RuleChild(null, new Scenario(at, [], "Scenario", "Runs", "", [Step("scenario")], [], "sc"))
            ], "rule-1");
            var feature = new Feature(at, [], "en", "Feature", "Origins", "",
            [
                new FeatureChild(null, new Background(at, "Background", "", "", [Step("feature")], "bg-feature"), null),
                new FeatureChild(rule, null, null)
            ]);

            yield return Envelope.Create(new TestRunStarted(zero, "trs"));
            yield return Envelope.Create(new GherkinDocument(uri, feature, []));
            yield return Envelope.Create(new Pickle("pickle", uri, "Runs", "en",
                [.. ids.Select(id => new PickleStep(null, ["step-" + id], "ps-" + id, PickleStepType.CONTEXT, "of the " + id))], [], ["sc"]));
            yield return Envelope.Create(new TestCase("tc", "pickle", [.. ids.Select(id => new TestStep(null, "ts-" + id, "ps-" + id, [], []))], "trs"));
            yield return Envelope.Create(new TestCaseStarted(0, "tcs", "tc", null, zero));
            foreach (var id in ids)
            {
                yield return Envelope.Create(new TestStepStarted("tcs", "ts-" + id, zero));
                yield return Envelope.Create(new TestStepFinished("tcs", "ts-" + id, new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero));
            }
            yield return Envelope.Create(new TestCaseFinished("tcs", zero, willBeRetried: false));
            yield return Envelope.Create(new TestRunFinished("", true, zero, null, "trs"));
        }
    }
}
