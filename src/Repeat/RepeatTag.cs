namespace Ohirok.Repeat
{
    /// <summary>
    /// The grammar of the <c>@repeat</c> tag: <c>@repeat:N</c> runs the scenario N times in all (the first run included),
    /// and <c>@repeat</c> alone uses the configured default count.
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

        /// <summary>Parses a repeat tag into the number of runs; <paramref name="error"/> says what is wrong when it returns false.</summary>
        public static bool TryParse(string tag, int defaultCount, out int count, out string error)
        {
            count = 0;
            error = "";
            var name = tag.TrimStart('@');
            var colon = name.IndexOf(':');
            if (colon < 0)
            {
                count = defaultCount;
                return true;
            }

            if (!int.TryParse(name.Substring(colon + 1).Trim(), out count) || count < 1)
            {
                count = 0;
                error = $"the repeat tag @{name} needs a positive number: write @{Name}:<count>, or @{Name} for the default count";
                return false;
            }
            return true;
        }
    }
}
