using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Ohirok.PluginChains.Common.Reporting
{
    /// <summary>
    /// Marker convention used to smuggle structured content through <see cref="Reqnroll.IReqnrollOutputHelper.WriteLine(string)"/>
    /// as self-describing custom HTML tags (&lt;ohirok-issue&gt;/&lt;ohirok-embed&gt;/&lt;ohirok-step&gt;), so a reporting
    /// formatter can recognize and parse them out of plain-text attachments. The test runner's output gets
    /// <see cref="ToPlainText"/> instead.
    /// </summary>
    public static class ReportMarkers
    {
        public const string IssueTag = "ohirok-issue";
        public const string EmbedTag = "ohirok-embed";
        public const string StepTag = "ohirok-step";
        public const string AtTag = "ohirok-at";
        public const string RetryTag = "ohirok-retry";

        /// <summary>
        /// A failed try that a retry took back: of a step (<paramref name="scope"/> "step") or of a step of a retried
        /// block ("block"). Written in the step's own output.
        /// </summary>
        public static string WrapRetryFailure(string scope, int attempt, string error, string? details, string message)
            => Wrap(RetryTag,
            [
                ("kind", (string?)"failed"),
                ("scope", scope),
                ("attempt", attempt.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("error", error),
                ("details", details)
            ], EscapeText(message));

        /// <summary>The line that says how a step's or a block's retry ended: a reader of the runner log needs it, the
        /// Ohirok report lists the attempts instead.</summary>
        public static string WrapRetryOutcome(string message)
            => Wrap(RetryTag, [("kind", (string?)"outcome")], EscapeText(message));

        /// <summary>A step of a retried block that was not run, an earlier one of the block having failed.</summary>
        public static string WrapRetrySkipped(string message)
            => Wrap(RetryTag, [("kind", (string?)"skipped")], EscapeText(message));

        /// <summary>Written between steps when a block is run again: its last <paramref name="steps"/> steps were the failed
        /// attempt number <paramref name="attempt"/>.</summary>
        public static string WrapBlockRestart(int attempt, int steps, string message)
            => Wrap(RetryTag,
            [
                ("kind", (string?)"restart"),
                ("attempt", attempt.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("steps", steps.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ], EscapeText(message));

        private static readonly Regex At = new($@"^<{AtTag} step=""(?<step>\d+)"">(?<content>.*)</{AtTag}>$",
            RegexOptions.Singleline | RegexOptions.Compiled);

        /// <summary>
        /// Output that reaches the formatters later than it was written: <paramref name="content"/> belongs after the
        /// scenario's step number <paramref name="stepsBefore"/> (0: before the first step).
        /// </summary>
        public static string WrapAt(int stepsBefore, string content) => $"<{AtTag} step=\"{stepsBefore}\">{content}</{AtTag}>";

        public static bool TryUnwrapAt(string body, out int stepsBefore, out string content)
        {
            var match = At.Match(body);
            stepsBefore = match.Success ? int.Parse(match.Groups["step"].Value) : 0;
            content = match.Success ? match.Groups["content"].Value : body;
            return match.Success;
        }

        /// <summary>
        /// For a step whose result is known only later (it runs outside its place in the scenario). Written without a
        /// <paramref name="status"/> in the step's own output, it names the step <paramref name="id"/>; written again with
        /// a status ("passed" or "failed") anywhere later in the same scenario, it gives that step its result. The Ohirok
        /// report marks such a step as run in parallel. The message
        /// stays readable text for formatters that do not know the tag.
        /// </summary>
        public static string WrapStep(string id, string message, string? status = null, double? durationMs = null, string? error = null)
            => Wrap(StepTag,
            [
                ("ref", (string?)id),
                ("status", status),
                ("duration", durationMs?.ToString("0", System.Globalization.CultureInfo.InvariantCulture)),
                ("error", error)
            ], EscapeText(message));

        /// <summary>Message is HTML-escaped: it is plain human-readable text, not markup, and must not break the tag it rides in.</summary>
        public static string WrapIssue(string category, string source, string? severity, string[]? tags, string[]? hashtags, string message)
            => Wrap(IssueTag,
            [
                ("category", (string?)category),
                ("source", source),
                ("severity", severity),
                ("tags", Join(tags)),
                ("hashtags", Join(hashtags))
            ], EscapeText(message));

        /// <summary>
        /// <paramref name="innerContent"/> is written verbatim (not escaped) - callout/raw-html embeds are rendered as
        /// HTML client-side by design (matches the pre-existing "rendered verbatim, never HTML-encoded" contract).
        /// </summary>
        public static string WrapEmbed(string kind, IEnumerable<(string Name, string? Value)> attributes, string innerContent = "")
        {
            var all = new List<(string, string?)> { ("kind", kind) };
            all.AddRange(attributes);
            return Wrap(EmbedTag, all, innerContent);
        }

        private static readonly Regex Marker = new(
            @"<(?<tag>ohirok-(?:issue|step|embed|retry))(?<attrs>(?:\s+[\w-]+=""[^""]*"")*)\s*>(?<content>.*?)</\k<tag>>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex Attribute = new(@"([\w-]+)=""([^""]*)""", RegexOptions.Compiled);

        /// <summary>
        /// The text as a person reads it in a console: every marker replaced by a short readable form. A form that starts
        /// with a label ("warning", "image", an issue category) gets it in brackets, or as <paramref name="label"/> draws it.
        /// </summary>
        public static string ToPlainText(string text, Func<string, string>? label = null)
            => text.IndexOf("<ohirok-", StringComparison.Ordinal) < 0
                ? text
                : Marker.Replace(text, marker => Describe(marker, label ?? (name => $"[{name}]")));

        private static string Describe(Match marker, Func<string, string> label)
        {
            var attributes = Attribute.Matches(marker.Groups["attrs"].Value).Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => WebUtility.HtmlDecode(m.Groups[2].Value));
            string Get(string name) => attributes.TryGetValue(name, out var value) ? value : "";
            var content = marker.Groups["content"].Value;

            return marker.Groups["tag"].Value switch
            {
                IssueTag => $"{label(Get("category"))} {WebUtility.HtmlDecode(content)}",
                StepTag or RetryTag => WebUtility.HtmlDecode(content),
                _ => Get("kind") switch
                {
                    "callout" => $"{label(Get("level"))} {HtmlToText(content)}",
                    "image-url" => $"{label("image")} {Get("url")}",
                    "image-data" => $"{label("image")} {Get("alt")}",
                    "raw-html" => $"{label("html")} {HtmlToText(content)}",
                    var kind => $"{label(kind)} {HtmlToText(content)}"
                }
            };
        }

        private static string HtmlToText(string html)
        {
            var text = Regex.Replace(html, @"<(style|script)\b.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"<a\s[^>]*?href=""(?<href>[^""]*)""[^>]*>(?<label>.*?)</a>", "${label} (${href})",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            text = Regex.Replace(text, "<[^>]*>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
        }

        private static string? Join(string[]? values)
            => values == null || values.Length == 0 ? null : string.Join(",", values);

        private static string Wrap(string tagName, IEnumerable<(string Name, string? Value)> attributes, string innerContent)
        {
            var sb = new StringBuilder("<").Append(tagName);
            foreach (var (name, value) in attributes)
            {
                if (string.IsNullOrEmpty(value)) continue;
                sb.Append(' ').Append(name).Append("=\"").Append(EscapeAttribute(value!)).Append('"');
            }
            sb.Append('>').Append(innerContent).Append("</").Append(tagName).Append('>');
            return sb.ToString();
        }

        private static string EscapeAttribute(string value)
            => EscapeText(value).Replace("\"", "&quot;");

        private static string EscapeText(string value)
            => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
