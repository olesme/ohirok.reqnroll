using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Reporting.Model;
using Ohirok.Reporting.Parsing;

namespace Ohirok.Reporting.History.FileSystem.Tests
{
    /// <summary>Output that reached the messages later than it happened: where the report puts it.</summary>
    [TestFixture]
    public class ParallelStepTests
    {
        [Test]
        public void AStepNamedByAStepMarkerRanInParallel()
        {
            var built = Build(("t0", ReportMarkers.WrapStep("1", "queued")));

            Assert.That(built.Steps.Select(s => s.RanInParallel), Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void TheResultOfAParallelStepIsShownOnThatStep()
        {
            var built = Build(
                ("t0", ReportMarkers.WrapStep("1", "queued")),
                ("hook", ReportMarkers.WrapStep("1", "passed after 20 ms", "passed", 20)));

            Assert.That(built.Steps[0].Attachments.Select(a => a.Body), Is.EqualTo(new[] { "queued", "passed after 20 ms" }));
            Assert.That(built.Hooks.SelectMany(h => h.Attachments), Is.Empty);
        }

        [Test]
        public void OutputWrittenBetweenStepsIsShownWhereItWasWritten()
        {
            var built = Build(
                ("hook", ReportMarkers.WrapAt(0, "before the first step")),
                ("hook", ReportMarkers.WrapAt(1, "between the steps")),
                ("hook", ReportMarkers.WrapAt(2, "after the last step")));

            Assert.That(built.OutputBeforeSteps.Select(a => a.Body), Is.EqualTo(new[] { "before the first step" }));
            Assert.That(built.Steps[0].OutputAfter.Select(a => a.Body), Is.EqualTo(new[] { "between the steps" }));
            Assert.That(built.Steps[1].OutputAfter.Select(a => a.Body), Is.EqualTo(new[] { "after the last step" }));
            Assert.That(built.Steps.SelectMany(s => s.Attachments), Is.Empty);
            Assert.That(built.Hooks.SelectMany(h => h.Attachments), Is.Empty);
        }

        [Test]
        public void AStepThatRanAgainIsListedOnceForEachRunWithItsOwnOutput()
        {
            // As Reqnroll writes a retried block: every run names the same test step, and the test case also lists an entry
            // for the repeated run that nothing refers to.
            var built = Build(["t0", "t0", "t1", "hook"], repeated: true, ("t0#1", "first"), ("t0#2", "second"));

            Assert.That(built.Steps.Select(s => s.Text), Is.EqualTo(new[] { "a", "a", "b" }));
            Assert.That(built.Steps.Select(s => s.Attachments.Select(a => a.Body).SingleOrDefault()),
                Is.EqualTo(new[] { "first", "second", null }));
        }

        [Test]
        public void AStepAddedByAnotherAttemptIsNotListedWhereItDidNotRun()
        {
            // The test case comes from the first attempt, which ran an added step; this one did not need it.
            var built = Build(["t0", "t1", "hook"], repeated: false, added: true);

            Assert.That(built.Steps.Select(s => s.Text), Is.EqualTo(new[] { "a", "b" }));
        }

        /// <summary>A scenario of two steps and an after hook; each output belongs to the test step it is given with.</summary>
        private static ReportAttempt Build(params (string TestStepId, string Body)[] outputs)
            => Build(["t0", "t1", "hook"], repeated: false, outputs);

        /// <summary>An output given for "t0#2" belongs to the second run of test step t0.</summary>
        private static ReportAttempt Build(string[] run, bool repeated, params (string TestStepId, string Body)[] outputs)
            => Build(run, repeated, false, outputs);

        private static ReportAttempt Build(string[] run, bool repeated, bool added, params (string TestStepId, string Body)[] outputs)
        {
            var zero = new Timestamp(0, 0);
            var steps = new[] { "a", "b" }.Select((text, i) =>
                new Step(new Location(i + 2, null), "Given ", StepKeywordType.CONTEXT, text, null, null, $"ast{i}")).ToList();
            var scenario = new Scenario(new Location(1, null), [], "Scenario", "s", "", steps, [], "sc");
            var feature = new Feature(new Location(1, null), [], "en", "Feature", "f", "", [new FeatureChild(null, null, scenario)]);
            var pickleSteps = steps.Select((s, i) =>
                new PickleStep(null, [s.Id], $"p{i}", PickleStepType.CONTEXT, s.Text)).ToList();
            var testSteps = pickleSteps.Select((p, i) => new TestStep(null, $"t{i}", p.Id, [], [])).ToList();
            testSteps.Add(new TestStep("h", "hook", null, null, null));
            if (added) testSteps.Add(new TestStep(null, "added", null, ["definition"], []));
            if (repeated) testSteps.Insert(1, new TestStep(null, "unreferenced", "p0", [], []));

            var envelopes = new List<Envelope>
            {
                Envelope.Create(new Hook("h", null, new SourceReference(null, null, null, null), null, HookType.AFTER_TEST_CASE)),
                Envelope.Create(new GherkinDocument("f.feature", feature, [])),
                Envelope.Create(new Pickle("pickle", "f.feature", "s", "en", pickleSteps, [], ["sc"])),
                Envelope.Create(new TestCase("case", "pickle", testSteps, "run")),
                Envelope.Create(new TestCaseStarted(0, "started", "case", null, zero))
            };
            var runs = new Dictionary<string, int>();
            foreach (var id in run)
            {
                var number = runs[id] = runs.GetValueOrDefault(id) + 1;
                envelopes.Add(Envelope.Create(new TestStepStarted("started", id, zero)));
                envelopes.AddRange(outputs.Where(o => o.TestStepId == id || o.TestStepId == $"{id}#{number}").Select(o => Envelope.Create(
                    new Attachment(o.Body, AttachmentContentEncoding.IDENTITY, null, "text/x.cucumber.log+plain", null,
                        "started", id, null, null, null, zero))));
                envelopes.Add(Envelope.Create(new TestStepFinished("started", id,
                    new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero)));
            }
            envelopes.Add(Envelope.Create(new TestCaseFinished("started", zero, willBeRetried: false)));

            return AllScenarios(EnvelopeModelBuilder.Build(envelopes).Root).Single().FinalAttempt!;
        }

        private static IEnumerable<ReportScenario> AllScenarios(ReportFolder folder)
            => folder.Features.SelectMany(f => f.Scenarios).Concat(folder.Subfolders.SelectMany(AllScenarios));
    }
}
