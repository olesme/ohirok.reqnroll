using System.Text.Json;
using System.Text.RegularExpressions;
using Ohirok.Reporting.Model;

namespace Ohirok.Reporting.Rendering
{
    /// <summary>The local images that feature-file descriptions refer to, as data: URIs on their run. They are read
    /// where the sources are, only from under the given root, and travel beside the .ndjson in an .images.json file,
    /// so a report can be combined on a machine without the sources.</summary>
    public sealed class DescriptionImages
    {
        private static readonly Regex Image = new Regex(@"!\[[^\]]*\]\(\s*(<[^>]*>|[^)\s]+)", RegexOptions.Compiled);
        private static readonly Regex Scheme = new Regex(@"^[a-z][a-z0-9+.-]+:", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif",
            [".svg"] = "image/svg+xml", [".webp"] = "image/webp",
        };

        private readonly string _root;
        private readonly ReportRun _run;
        private readonly HashSet<string> _seen;

        private DescriptionImages(ReportRun run, string root)
        {
            _run = run;
            _seen = new HashSet<string>(run.Images.Keys, StringComparer.Ordinal);
            _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }

        /// <summary>Adds the images the run does not have yet.</summary>
        public static void Collect(ReportRun run, string root) => new DescriptionImages(run, root).Folder(run.Root);

        public static string PathBeside(string ndjsonPath) => Path.ChangeExtension(ndjsonPath, ".images.json");

        public static void Save(ReportRun run, string ndjsonPath)
        {
            var path = PathBeside(ndjsonPath);
            if (run.Images.Count > 0) File.WriteAllText(path, JsonSerializer.Serialize(run.Images));
            else if (File.Exists(path)) File.Delete(path);
        }

        public static void Load(ReportRun run, string ndjsonPath)
        {
            var path = PathBeside(ndjsonPath);
            if (!File.Exists(path)) return;
            foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!)
            {
                // The file comes with a build artifact: only image data is taken from it.
                if (pair.Value.StartsWith("data:image/", StringComparison.Ordinal)) run.Images[pair.Key] = pair.Value;
            }
        }

        private void Folder(ReportFolder folder)
        {
            foreach (var sub in folder.Subfolders) Folder(sub);
            foreach (var feature in folder.Features)
            {
                var uri = feature.Uri.Replace('\\', '/');
                var at = uri.Substring(0, uri.LastIndexOf('/') + 1);
                Add(at, feature.Uri, feature.Description, feature.BackgroundDescription);
                Scenarios(at, feature.Uri, feature.Scenarios, feature.ScenarioOutlines);
                foreach (var rule in feature.Rules)
                {
                    Add(at, feature.Uri, rule.Description, rule.BackgroundDescription);
                    Scenarios(at, feature.Uri, rule.Scenarios, rule.ScenarioOutlines);
                }
            }
        }

        private void Scenarios(string at, string feature, List<ReportScenario> scenarios, List<ReportScenarioOutline> outlines)
        {
            foreach (var scenario in scenarios) Add(at, feature, scenario.Description);
            foreach (var outline in outlines)
            {
                Add(at, feature, outline.Description);
                foreach (var set in outline.ExampleSets)
                {
                    Add(at, feature, set.Description);
                    foreach (var row in set.Scenarios) Add(at, feature, row.Description);
                }
            }
        }

        private void Add(string at, string feature, params string?[] descriptions)
        {
            foreach (var description in descriptions)
            {
                if (description == null) continue;
                foreach (Match match in Image.Matches(description))
                {
                    var reference = match.Groups[1].Value.Trim('<', '>');
                    if (Scheme.IsMatch(reference)) continue;
                    var path = Resolve(at, reference);
                    if (_seen.Add(path)) Embed(path, reference, feature);
                }
            }
        }

        // The same rule as resolveAssetPath in report.js.
        private static string Resolve(string at, string reference)
        {
            var parts = new List<string>();
            foreach (var part in (at + Uri.UnescapeDataString(reference).Replace('\\', '/')).Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..") parts.RemoveAt(parts.Count - 1);
                else parts.Add(part);
            }
            return string.Join("/", parts);
        }

        private void Embed(string path, string reference, string feature)
        {
            var file = Path.GetFullPath(Path.Combine(_root, path));
            var problem = !file.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? "is outside " + _root
                : !Types.TryGetValue(Path.GetExtension(file), out var type) ? "is not a png, jpg, gif, svg or webp file"
                : !File.Exists(file) ? "was not found at " + file
                : null;
            if (problem != null)
            {
                Console.Error.WriteLine($"Ohirok report: image '{reference}' of {feature} {problem}; it is not embedded.");
                return;
            }

            _run.Images[path] = "data:" + Types[Path.GetExtension(file)] + ";base64," + Convert.ToBase64String(File.ReadAllBytes(file));

        }
    }
}