using System.Text;
using System.Text.RegularExpressions;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Reporting.Model;

namespace Ohirok.Reporting.Parsing
{
    /// <summary>
    /// Recovers structured <see cref="ReportIssue"/> summaries that <c>OhirokReportOutputExtensions.ReportIssue</c>
    /// smuggles through plain-text WriteLine attachments as <c>&lt;ohirok-issue&gt;</c> tags (see <see cref="ReportMarkers"/>).
    /// Only that tag is recognized and stripped here - <see cref="ReportMarkers.EmbedTag"/> tags are deliberately left
    /// untouched in the returned text so the client-side renderer (report.js) can recognize them directly from the
    /// attachment body without a server-side round-trip through this model.
    /// </summary>
    public static class IssueMarkerParser
    {
        private static readonly Regex IssueTagPattern = new Regex(
            $"<{ReportMarkers.IssueTag}(?<attrs>(?:\\s+[\\w-]+=\"[^\"]*\")*)\\s*>(?<message>.*?)</{ReportMarkers.IssueTag}>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex StepTagPattern = new Regex(
            $"<{ReportMarkers.StepTag}(?<attrs>(?:\\s+[\\w-]+=\"[^\"]*\")*)\\s*>(?<message>.*?)</{ReportMarkers.StepTag}>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex RetryTagPattern = new Regex(
            $"<{ReportMarkers.RetryTag}(?<attrs>(?:\\s+[\\w-]+=\"[^\"]*\")*)\\s*>(?<message>.*?)</{ReportMarkers.RetryTag}>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex AttributePattern = new Regex(
            "([\\w-]+)=\"([^\"]*)\"", RegexOptions.Compiled);

        public sealed class ScanResult
        {
            public List<ReportIssueSummary> Issues { get; } = [];
            public List<StepMarker> Steps { get; } = [];
            public List<RetryMarker> Retries { get; } = [];
        }

        /// <summary>An <c>&lt;ohirok-retry&gt;</c> tag (see <see cref="ReportMarkers.WrapRetryFailure"/>).</summary>
        public sealed class RetryMarker
        {
            /// <summary>"failed", "skipped" or "restart".</summary>
            public string Kind { get; set; } = "";
            public string? Scope { get; set; }
            public int Attempt { get; set; }
            public int Steps { get; set; }
            public string Error { get; set; } = "";
            public string? Details { get; set; }
        }

        /// <summary>An <c>&lt;ohirok-step&gt;</c> tag (see <see cref="ReportMarkers.WrapStep"/>).</summary>
        public sealed class StepMarker
        {
            public string Ref { get; set; } = "";
            public string? Status { get; set; }
            public double? DurationMs { get; set; }
            public string? Error { get; set; }
        }

        /// <summary>
        /// Scans a single text attachment body for &lt;ohirok-issue&gt; tags, appending any found summaries into
        /// <paramref name="result"/>. Returns the body with those tags removed, or null if nothing but tag(s)
        /// remained (the common case - a pure <c>.ReportIssue(...)</c> WriteLine has no other text).
        /// </summary>
        public static string? Scan(string? body, ScanResult result)
        {
            if (string.IsNullOrEmpty(body) || body!.IndexOf('<') < 0)
                return body;

            var afterIssues = StripTag(body!, IssueTagPattern, m => ApplyIssue(m.Groups["attrs"].Value, m.Groups["message"].Value, result));

            // Retry tags become the step's status and the list of attempts, not output.
            afterIssues = StripTag(afterIssues, RetryTagPattern, m => result.Retries.Add(ToRetryMarker(m.Groups["attrs"].Value)));

            // A step tag is replaced by its text: the step keeps showing what happened.
            var position = 0;
            var withSteps = new StringBuilder();
            foreach (Match match in StepTagPattern.Matches(afterIssues))
            {
                withSteps.Append(afterIssues, position, match.Index - position).Append(Unescape(match.Groups["message"].Value));
                position = match.Index + match.Length;
                result.Steps.Add(ToStepMarker(match.Groups["attrs"].Value));
            }
            withSteps.Append(afterIssues, position, afterIssues.Length - position);

            var text = withSteps.ToString().Trim();
            return text.Length == 0 ? null : text;
        }

        private static string StripTag(string body, Regex pattern, Action<Match> onMatch)
        {
            var remaining = new StringBuilder();
            var pos = 0;

            foreach (Match match in pattern.Matches(body))
            {
                remaining.Append(body, pos, match.Index - pos);
                onMatch(match);
                pos = match.Index + match.Length;
            }

            remaining.Append(body, pos, body.Length - pos);
            return remaining.ToString();
        }

        private static RetryMarker ToRetryMarker(string attrsText)
        {
            var attrs = AttributePattern.Matches(attrsText).Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => Unescape(m.Groups[2].Value));
            string? Get(string name) => attrs.TryGetValue(name, out var value) ? value : null;
            return new RetryMarker
            {
                Kind = Get("kind") ?? "",
                Scope = Get("scope"),
                Attempt = int.TryParse(Get("attempt"), out var attempt) ? attempt : 0,
                Steps = int.TryParse(Get("steps"), out var steps) ? steps : 0,
                Error = Get("error") ?? "",
                Details = Get("details")
            };
        }

        private static StepMarker ToStepMarker(string attrsText)
        {
            var marker = new StepMarker();
            foreach (Match m in AttributePattern.Matches(attrsText))
            {
                var value = Unescape(m.Groups[2].Value);
                switch (m.Groups[1].Value)
                {
                    case "ref": marker.Ref = value; break;
                    case "status": marker.Status = value; break;
                    case "error": marker.Error = value; break;
                    case "duration" when double.TryParse(value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var ms): marker.DurationMs = ms; break;
                }
            }
            return marker;
        }

        private static void ApplyIssue(string attrsText, string message, ScanResult result)
        {
            var attrs = new Dictionary<string, string>();
            foreach (Match m in AttributePattern.Matches(attrsText))
                attrs[m.Groups[1].Value] = Unescape(m.Groups[2].Value);

            var category = attrs.TryGetValue("category", out var c) && System.Enum.TryParse<ReportIssueCategory>(c, out var parsed)
                ? parsed
                : ReportIssueCategory.Custom;

            result.Issues.Add(new ReportIssueSummary
            {
                SourcePlugin = attrs.TryGetValue("source", out var src) ? src : "",
                Category = category,
                Severity = attrs.TryGetValue("severity", out var sev) ? sev : null,
                Message = Unescape(message),
                Tags = attrs.TryGetValue("tags", out var tags) && tags.Length > 0 ? [.. tags.Split(',')] : [],
                Hashtags = attrs.TryGetValue("hashtags", out var hashtags) && hashtags.Length > 0 ? [.. hashtags.Split(',')] : []
            });
        }

        private static string Unescape(string value)
            => value.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&amp;", "&");
    }
}
