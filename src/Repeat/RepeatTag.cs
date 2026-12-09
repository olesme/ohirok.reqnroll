namespace Ohirok.Repeat
{
    /// <summary>What a <c>@repeat:</c> tag asks for: how many runs, and how many of them may be active at once.</summary>
    public sealed class RepeatSpec(int count, int? limit)
    {
        public int Count { get; } = count;

        /// <summary>The most runs that may be active at once, or null when the test runner alone decides.</summary>
        public int? Limit { get; } = limit;
    }

    /// <summary>
    /// The grammar of the value of <c>@repeat:</c>: <c>N</c>, <c>N:sequential</c>, <c>N:parallel</c> and
    /// <c>N:parallel:K</c>. Sequential allows one run at a time, <c>parallel:K</c> at most K, and plain
    /// <c>parallel</c> or no mode leaves it to the test runner.
    /// </summary>
    public static class RepeatTag
    {
        public const string Name = "repeat";

        /// <summary>True when <paramref name="tag"/> (with or without <c>@</c>) is a repeat tag, valid or not.</summary>
        public static bool IsRepeat(string tag)
        {
            var name = tag.TrimStart('@');
            var colon = name.IndexOf(':');
            return string.Equals(colon < 0 ? name : name.Substring(0, colon), Name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Parses a repeat tag; <paramref name="error"/> says what is wrong when it returns false.</summary>
        public static bool TryParse(string tag, out RepeatSpec? spec, out string error)
        {
            spec = null;
            error = "";
            var name = tag.TrimStart('@');
            var colon = name.IndexOf(':');
            var parts = colon < 0 ? [] : name.Substring(colon + 1).Split(':').Select(p => p.Trim()).ToArray();

            if (parts.Length == 0 || !int.TryParse(parts[0], out var count) || count < 1)
            {
                error = $"the repeat tag @{name} needs a positive number: write @{Name}:<count>";
                return false;
            }

            int? limit = null;
            if (parts.Length >= 2)
            {
                switch (parts[1].ToLowerInvariant())
                {
                    case "sequential" when parts.Length == 2:
                        limit = 1;
                        break;
                    case "parallel" when parts.Length == 2:
                        break;
                    case "parallel" when parts.Length == 3 && int.TryParse(parts[2], out var k) && k >= 1:
                        limit = k;
                        break;
                    default:
                        error = $"the repeat tag @{name} has an unknown mode: write @{Name}:<count>, @{Name}:<count>:sequential, @{Name}:<count>:parallel or @{Name}:<count>:parallel:<limit>";
                        return false;
                }
            }
            if (parts.Length > 3)
            {
                error = $"the repeat tag @{name} has too many parts";
                return false;
            }

            spec = new RepeatSpec(count, limit);
            return true;
        }
    }
}
