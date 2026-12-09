using NUnit.Framework;
using Ohirok.Repeat;

namespace RepeatTransformationNUnitTests;

public class RepeatTagTests
{
    [TestCase("@repeat:5", 5)]
    [TestCase("repeat:5", 5)]
    [TestCase("@Repeat:12", 12)]
    [TestCase("@repeat:1", 1)]
    public void A_valid_tag_gives_its_count(string tag, int expected)
    {
        Assert.That(RepeatTag.TryParse(tag, 2, out var count, out var error), Is.True, error);
        Assert.That(count, Is.EqualTo(expected));
    }

    [TestCase(2)]
    [TestCase(7)]
    public void A_tag_without_a_number_gives_the_default_count(int defaultCount)
    {
        Assert.That(RepeatTag.TryParse("@repeat", defaultCount, out var count, out var error), Is.True, error);
        Assert.That(count, Is.EqualTo(defaultCount));
    }

    [TestCase("@repeat:")]
    [TestCase("@repeat:0")]
    [TestCase("@repeat:-2")]
    [TestCase("@repeat:many")]
    [TestCase("@repeat:5:sequential")]
    [TestCase("@repeat:5:parallel:3")]
    public void An_invalid_tag_says_what_is_wrong(string tag)
    {
        Assert.That(RepeatTag.TryParse(tag, 2, out var count, out var error), Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(0));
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
