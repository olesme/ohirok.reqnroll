using System.Text.Json.Serialization;

namespace Ohirok.Reporting.Config
{
    public class ReportFilterGroup
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        /// <summary>A tag prefix followed by <c>*</c>, such as <c>@area:*</c>: the options are the values found after the
        /// prefix. Instead of <see cref="Options"/>.</summary>
        [JsonPropertyName("match")]
        public string Match { get; set; } = "";

        /// <summary>Colour of the options found through <see cref="Match"/>.</summary>
        [JsonPropertyName("bg")]
        public string Bg { get; set; } = "#546e7a";

        [JsonPropertyName("fg")]
        public string Fg { get; set; } = "";

        /// <summary>A scenario gets every option that matches, not only the first. Always so with <see cref="Match"/>.</summary>
        [JsonPropertyName("allowMultipleMatches")]
        public bool AllowMultipleMatches { get; set; }

        [JsonPropertyName("options")]
        public List<ReportFilterOption> Options { get; set; } = new List<ReportFilterOption>();

        [JsonPropertyName("otherLabel")]
        public string OtherLabel { get; set; } = "Other";

        [JsonPropertyName("otherBg")]
        public string OtherBg { get; set; } = "#9e9e9e";

        /// <summary>Text colour of the "other" bucket. Empty (default): readable black or white on <see cref="OtherBg"/>.</summary>
        [JsonPropertyName("otherFg")]
        public string OtherFg { get; set; } = "";
    }
}
