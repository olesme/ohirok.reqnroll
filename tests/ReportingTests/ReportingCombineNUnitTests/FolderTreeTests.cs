using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.Reporting.Parsing;

namespace Ohirok.Reporting.Combine.Tests
{
    [TestFixture]
    public class FolderTreeTests
    {
        [Test]
        public void StepsUpAndIntoTheSameFolderAreNotFolders()
        {
            // Feature files linked from beside the test project have such a path.
            const string uri = "../Features/./Cart/cart.feature";
            var step = new Step(new Location(2, null), "Given ", StepKeywordType.CONTEXT, "a", null, null, "ast");
            var scenario = new Scenario(new Location(1, null), [], "Scenario", "s", "", [step], [], "sc");
            var feature = new Feature(new Location(1, null), [], "en", "Feature", "Cart", "", [new FeatureChild(null, null, scenario)]);

            var root = EnvelopeModelBuilder.Build(
            [
                Envelope.Create(new GherkinDocument(uri, feature, [])),
                Envelope.Create(new Pickle("pickle", uri, "s", "en", [], [], ["sc"]))
            ]).Root;

            var features = root.Subfolders.Single();
            Assert.That(features.Name, Is.EqualTo("Features"));
            Assert.That(features.Subfolders.Single().Name, Is.EqualTo("Cart"));
        }
    }
}
