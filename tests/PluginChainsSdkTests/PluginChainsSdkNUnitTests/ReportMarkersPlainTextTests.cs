using NUnit.Framework;
using Ohirok.PluginChains.Common.Reporting;

namespace PluginChainsSdkNUnitTests;

public class ReportMarkersPlainTextTests
{
    [Test]
    public void IssueBecomesCategoryAndMessage()
        => Assert.That(
            ReportMarkers.ToPlainText(ReportMarkers.WrapIssue("RetrySucceeded", "Ohirok.Retry", null, ["@a"], null,
                "Test succeeded on attempt <2> & passed")),
            Is.EqualTo("[RetrySucceeded] Test succeeded on attempt <2> & passed"));

    [Test]
    public void StepResultKeepsItsMessage()
        => Assert.That(ReportMarkers.ToPlainText(ReportMarkers.WrapStep("p1", "I wait passed in 20 ms", "passed", 20)),
            Is.EqualTo("I wait passed in 20 ms"));

    [Test]
    public void CalloutBecomesLevelAndText()
        => Assert.That(
            ReportMarkers.ToPlainText(ReportMarkers.WrapEmbed("callout", [("level", "warning")],
                "<strong>Slow</strong> answer:\n 1.8&nbsp;s &amp; rising")),
            Is.EqualTo("[warning] Slow answer: 1.8 s & rising"));

    [Test]
    public void ImagesNameTheirAddressOrAltText()
    {
        Assert.That(ReportMarkers.ToPlainText(ReportMarkers.WrapEmbed("image-url", [("url", "https://x/y.png?a=1&b=2")])),
            Is.EqualTo("[image] https://x/y.png?a=1&b=2"));
        Assert.That(
            ReportMarkers.ToPlainText(ReportMarkers.WrapEmbed("image-data",
                [("data", "data:image/png;base64,AAAA"), ("alt", "cart")])),
            Is.EqualTo("[image] cart"));
    }

    [Test]
    public void HtmlKeepsItsTextAndLinks()
        => Assert.That(
            ReportMarkers.ToPlainText(ReportMarkers.WrapEmbed("raw-html", [("expanded", "true")],
                "<style>a{color:red}</style><div>Trace: <a target=\"_blank\" href=\"https://t/1?a=1&amp;b=2\">open</a></div>")),
            Is.EqualTo("[html] Trace: open (https://t/1?a=1&b=2)"));

    [Test]
    public void TheCallerCanDrawTheLabels()
        => Assert.That(
            ReportMarkers.ToPlainText(
                "[warning] as typed " + ReportMarkers.WrapEmbed("callout", [("level", "warning")], "slow")
                    + ReportMarkers.WrapIssue("RetrySucceeded", "Ohirok.Retry", null, null, null, "again"),
                label => $"*{label}*"),
            Is.EqualTo("[warning] as typed *warning* slow*RetrySucceeded* again"));

    [Test]
    public void TextAroundAMarkerStays()
        => Assert.That(ReportMarkers.ToPlainText("before " + ReportMarkers.WrapEmbed("raw-html", [], "<b>x</b>") + " after <b>"),
            Is.EqualTo("before [html] x after <b>"));
}
