using NUnit.Framework;
using Ohirok.Repeat;

namespace RepeatTransformationNUnitTests;

public class RepeatTagTests
{
    [TestCase("@repeat:5", 5, null)]
    [TestCase("repeat:5", 5, null)]
    [TestCase("@Repeat:12", 12, null)]
    [TestCase("@repeat:5:sequential", 5, 1)]
    [TestCase("@repeat:5:Sequential", 5, 1)]
    [TestCase("@repeat:5:parallel", 5, null)]
    [TestCase("@repeat:5:parallel:3", 5, 3)]
    public void A_valid_tag_gives_its_count_and_limit(string tag, int count, int? limit)
    {
        Assert.That(RepeatTag.TryParse(tag, out var spec, out var error), Is.True, error);
        Assert.Multiple(() =>
        {
            Assert.That(spec!.Count, Is.EqualTo(count));
            Assert.That(spec.Limit, Is.EqualTo(limit));
        });
    }

    [TestCase("@repeat")]
    [TestCase("@repeat:")]
    [TestCase("@repeat:0")]
    [TestCase("@repeat:-2")]
    [TestCase("@repeat:many")]
    [TestCase("@repeat:5:fast")]
    [TestCase("@repeat:5:sequential:2")]
    [TestCase("@repeat:5:parallel:0")]
    [TestCase("@repeat:5:parallel:x")]
    [TestCase("@repeat:5:parallel:3:1")]
    public void An_invalid_tag_says_what_is_wrong(string tag)
    {
        Assert.That(RepeatTag.TryParse(tag, out var spec, out var error), Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(spec, Is.Null);
            Assert.That(error, Does.Contain("repeat tag"));
        });
    }

    [TestCase("@repeat:5", true)]
    [TestCase("@REPEAT", true)]
    [TestCase("@repeating", false)]
    [TestCase("@retry:2", false)]
    public void Only_the_repeat_name_is_a_repeat_tag(string tag, bool expected)
        => Assert.That(RepeatTag.IsRepeat(tag), Is.EqualTo(expected));
}
