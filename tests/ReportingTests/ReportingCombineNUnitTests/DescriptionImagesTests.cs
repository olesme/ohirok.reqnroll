using NUnit.Framework;
using Ohirok.Reporting.Model;
using Ohirok.Reporting.Rendering;

namespace Ohirok.Reporting.Combine.Tests
{
    [TestFixture]
    public class DescriptionImagesTests
    {
        private string _temp = "";

        [SetUp]
        public void CreateSources()
        {
            _temp = Path.Combine(Path.GetTempPath(), "ohirok-images-" + Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(Path.Combine(_temp, "root", "Features", "Images"));
            File.WriteAllText(Path.Combine(_temp, "root", "Features", "Images", "a b.svg"), "<svg/>");
            File.WriteAllText(Path.Combine(_temp, "secret.png"), "not yours");
        }

        [TearDown]
        public void DeleteSources() => Directory.Delete(_temp, recursive: true);

        private static ReportRun RunDescribing(string description) => new()
        {
            Root = new ReportFolder { Features = { new ReportFeature { Uri = "Features/x.feature", Description = description } } }
        };

        [Test]
        public void ImagesAreFoundFromTheFeatureFolder_AndOnlyUnderTheRoot()
        {
            var run = RunDescribing("![a](Images/a%20b.svg)\n![up](../../secret.png)\n![gone](Images/none.png)\n![web](https://example.com/a.png)");

            DescriptionImages.Collect(run, Path.Combine(_temp, "root"));

            Assert.That(run.Images.Keys, Is.EqualTo(new[] { "Features/Images/a b.svg" }));
            Assert.That(run.Images.Values.Single(), Does.StartWith("data:image/svg+xml;base64,"));
        }

        [Test]
        public void ImagesTravelBesideTheNdjson_AndOnlyImageDataIsTakenBack()
        {
            var ndjson = Path.Combine(_temp, "run.ndjson");
            var run = RunDescribing("![a](Images/a%20b.svg)");
            DescriptionImages.Collect(run, Path.Combine(_temp, "root"));
            DescriptionImages.Save(run, ndjson);

            var loaded = new ReportRun();
            DescriptionImages.Load(loaded, ndjson);
            Assert.That(loaded.Images, Is.EqualTo(run.Images));

            File.WriteAllText(DescriptionImages.PathBeside(ndjson), "{\"x.png\":\"javascript:alert(1)\"}");
            var tampered = new ReportRun();
            DescriptionImages.Load(tampered, ndjson);
            Assert.That(tampered.Images, Is.Empty);
        }
    }
}
