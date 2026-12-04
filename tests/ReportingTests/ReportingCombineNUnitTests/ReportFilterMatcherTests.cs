using NUnit.Framework;
using Ohirok.Reporting.Config;
using Ohirok.Reporting.Model;
using Ohirok.Reporting.Parsing;

namespace Ohirok.Reporting.Combine.Tests
{
    [TestFixture]
    public class ReportFilterMatcherTests
    {
        private static string[] Labels(ReportFilterGroup group, params string[] tags) =>
            ReportFilterMatcher.Match(new ReportScenario { Tags = [.. tags] }, [group]).Select(m => m.Label).ToArray();

        private static ReportFilterGroup Suites(bool multiple) => new()
        {
            Name = "Suite",
            AllowMultipleMatches = multiple,
            Options = [new() { Label = "Smoke", Match = "@smoke" }, new() { Label = "Regression", Match = "@regression" }],
        };

        [Test]
        public void FirstMatchingOptionOnlyByDefault() =>
            Assert.That(Labels(Suites(false), "Smoke", "Regression"), Is.EqualTo(new[] { "Smoke" }));

        [Test]
        public void EveryMatchingOptionWhenAllowed() =>
            Assert.That(Labels(Suites(true), "Smoke", "Regression"), Is.EqualTo(new[] { "Smoke", "Regression" }));

        [Test]
        public void OtherOnlyWhenNothingMatches() =>
            Assert.That(Labels(Suites(true), "wip"), Is.EqualTo(new[] { "Other" }));

        [TestCase("@area:*")]
        [TestCase("area:*")]
        public void PrefixGivesOneOptionPerValue(string match) =>
            Assert.That(
                Labels(new() { Name = "Area", Match = match }, "area:Reporting", "Area:reporting", "area:Admin", "area:", "p1"),
                Is.EqualTo(new[] { "Reporting", "Admin" }));

        [TestCase("@area:")]
        [TestCase("*")]
        [TestCase("@a*:*")]
        public void PrefixMustEndWithTheOnlyWildcard(string match) =>
            Assert.That(() => Labels(new() { Name = "Area", Match = match }, "area:x"), Throws.InvalidOperationException);
    }
}
