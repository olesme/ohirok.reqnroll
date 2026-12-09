using NUnit.Framework;
using Ohirok.Parallel;

namespace ParallelScenarioNUnitTests;

public class ParallelTagTests
{
    [TestCase("@sequential", ParallelKind.Max, 1, null)]
    [TestCase("sequential", ParallelKind.Max, 1, null)]
    [TestCase("@Sequential", ParallelKind.Max, 1, null)]
    [TestCase("@parallel:max:1", ParallelKind.Max, 1, null)]
    [TestCase("@parallel:max:3", ParallelKind.Max, 3, null)]
    [TestCase("@PARALLEL:MAX:12", ParallelKind.Max, 12, null)]
    [TestCase("@exclusive", ParallelKind.Exclusive, 0, null)]
    [TestCase("@parallel:none", ParallelKind.Exclusive, 0, null)]
    [TestCase("@parallel:group:db", ParallelKind.Group, 0, "db")]
    [TestCase("@parallel:group:Browser-Tests", ParallelKind.Group, 0, "Browser-Tests")]
    public void A_valid_tag_gives_its_meaning(string tag, ParallelKind kind, int max, string? group)
    {
        Assert.That(ParallelTag.TryParse(tag, out var spec, out var error), Is.True, error);
        Assert.Multiple(() =>
        {
            Assert.That(spec!.Kind, Is.EqualTo(kind));
            Assert.That(spec.Max, Is.EqualTo(max));
            Assert.That(spec.Group, Is.EqualTo(group));
        });
    }

    [TestCase("@parallel")]
    [TestCase("@parallel:")]
    [TestCase("@parallel:max")]
    [TestCase("@parallel:max:")]
    [TestCase("@parallel:max:0")]
    [TestCase("@parallel:max:-1")]
    [TestCase("@parallel:max:many")]
    [TestCase("@parallel:group")]
    [TestCase("@parallel:group:")]
    [TestCase("@parallel:group:two words")]
    [TestCase("@parallel:fast")]
    [TestCase("@parallel:none:1")]
    [TestCase("@sequential:2")]
    [TestCase("@exclusive:yes")]
    public void An_invalid_tag_says_what_is_wrong(string tag)
    {
        Assert.That(ParallelTag.TryParse(tag, out var spec, out var error), Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(spec, Is.Null);
            Assert.That(error, Does.Contain("parallelism tag"));
        });
    }

    [TestCase("@sequential", true)]
    [TestCase("@exclusive", true)]
    [TestCase("@parallel:max:2", true)]
    [TestCase("@parallel", true)]
    [TestCase("@parallelism", false)]
    [TestCase("@sequentially", false)]
    [TestCase("@retry:2", false)]
    public void Only_the_parallelism_names_are_parallelism_tags(string tag, bool expected)
        => Assert.That(ParallelTag.IsParallelism(tag), Is.EqualTo(expected));
}
