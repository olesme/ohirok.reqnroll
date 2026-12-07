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

        /// <summary>A scenario of two steps and an after hook; each output belongs to the test step it is given with.</summary>
        private static ReportAttempt Build(params (string TestStepId, string Body)[] outputs)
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

            var envelopes = new List<Envelope>
            {
                Envelope.Create(new Hook("h", null, new SourceReference(null, null, null, null), null, HookType.AFTER_TEST_CASE)),
                Envelope.Create(new GherkinDocument("f.feature", feature, [])),
                Envelope.Create(new Pickle("pickle", "f.feature", "s", "en", pickleSteps, [], ["sc"])),
                Envelope.Create(new TestCase("case", "pickle", testSteps, "run")),
                Envelope.Create(new TestCaseStarted(0, "started", "case", null, zero))
            };
            foreach (var testStep in testSteps)
            {
                envelopes.Add(Envelope.Create(new TestStepStarted("started", testStep.Id, zero)));
                envelopes.AddRange(outputs.Where(o => o.TestStepId == testStep.Id).Select(o => Envelope.Create(
                    new Attachment(o.Body, AttachmentContentEncoding.IDENTITY, null, "text/x.cucumber.log+plain", null,
                        "started", testStep.Id, null, null, null, zero))));
                envelopes.Add(Envelope.Create(new TestStepFinished("started", testStep.Id,
                    new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero)));
            }
            envelopes.Add(Envelope.Create(new TestCaseFinished("started", zero, willBeRetried: false)));

            return AllScenarios(EnvelopeModelBuilder.Build(envelopes).Root).Single().FinalAttempt!;
        }

        private static IEnumerable<ReportScenario> AllScenarios(ReportFolder folder)
            => folder.Features.SelectMany(f => f.Scenarios).Concat(folder.Subfolders.SelectMany(AllScenarios));
    }
}
