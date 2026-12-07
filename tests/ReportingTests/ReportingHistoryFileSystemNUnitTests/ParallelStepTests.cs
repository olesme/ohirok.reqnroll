using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Reporting.Model;
using Ohirok.Reporting.Parsing;

namespace Ohirok.Reporting.History.FileSystem.Tests
{
    [TestFixture]
    public class ParallelStepTests
    {
        [Test]
        public void AStepNamedByAStepMarkerRanInParallel()
        {
            var zero = new Timestamp(0, 0);
            var steps = new[] { "a", "b" }.Select((text, i) =>
                new Step(new Location(i + 2, null), "Given ", StepKeywordType.CONTEXT, text, null, null, $"ast{i}")).ToList();
            var scenario = new Scenario(new Location(1, null), [], "Scenario", "s", "", steps, [], "sc");
            var feature = new Feature(new Location(1, null), [], "en", "Feature", "f", "", [new FeatureChild(null, null, scenario)]);
            var pickleSteps = steps.Select((s, i) =>
                new PickleStep(null, [s.Id], $"p{i}", PickleStepType.CONTEXT, s.Text)).ToList();
            var testSteps = pickleSteps.Select((p, i) => new TestStep(null, $"t{i}", p.Id, [], [])).ToList();
            var marker = new Attachment(ReportMarkers.WrapStep("1", "queued"), AttachmentContentEncoding.IDENTITY, null,
                "text/x.cucumber.log+plain", null, "started", "t0", null, null, null, zero);

            var envelopes = new List<Envelope>
            {
                Envelope.Create(new GherkinDocument("f.feature", feature, [])),
                Envelope.Create(new Pickle("pickle", "f.feature", "s", "en", pickleSteps, [], ["sc"])),
                Envelope.Create(new TestCase("case", "pickle", testSteps, "run")),
                Envelope.Create(new TestCaseStarted(0, "started", "case", null, zero))
            };
            foreach (var testStep in testSteps)
            {
                envelopes.Add(Envelope.Create(new TestStepStarted("started", testStep.Id, zero)));
                if (testStep.Id == "t0") envelopes.Add(Envelope.Create(marker));
                envelopes.Add(Envelope.Create(new TestStepFinished("started", testStep.Id,
                    new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero)));
            }
            envelopes.Add(Envelope.Create(new TestCaseFinished("started", zero, willBeRetried: false)));

            var built = AllScenarios(EnvelopeModelBuilder.Build(envelopes).Root).Single().FinalAttempt!.Steps;

            Assert.That(built.Select(s => s.RanInParallel), Is.EqualTo(new[] { true, false }));
        }

        private static IEnumerable<ReportScenario> AllScenarios(ReportFolder folder)
            => folder.Features.SelectMany(f => f.Scenarios).Concat(folder.Subfolders.SelectMany(AllScenarios));
    }
}
