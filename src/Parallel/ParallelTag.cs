namespace Ohirok.Parallel
{
    public enum ParallelKind
    {
        /// <summary>At most <see cref="ParallelSpec.Max"/> runs of the scenario at a time; other tests are free.</summary>
        Max,

        /// <summary>The scenario belongs to a named group whose limit is in the configuration.</summary>
        Group,

        /// <summary>No other test runs at the same time.</summary>
        Exclusive,
    }

    public sealed class ParallelSpec
    {
        public ParallelSpec(ParallelKind kind, int max, string? group)
        {
            Kind = kind;
            Max = max;
            Group = group;
        }

        public ParallelKind Kind { get; }

        /// <summary>The limit of <see cref="ParallelKind.Max"/>, otherwise 0.</summary>
        public int Max { get; }

        /// <summary>The name of the group of <see cref="ParallelKind.Group"/>, otherwise null.</summary>
        public string? Group { get; }
    }

    /// <summary>
    /// The grammar of the scenario parallelism tags: <c>@sequential</c> (the same as <c>@parallel:max:1</c>),
    /// <c>@parallel:max:K</c>, <c>@parallel:group:Name</c>, and <c>@exclusive</c> (the same as <c>@parallel:none</c>).
    /// </summary>
    public static class ParallelTag
    {
        const string Parallel = "parallel";
        const string Sequential = "sequential";
        const string Exclusive = "exclusive";

        /// <summary>True when <paramref name="tag"/> (with or without <c>@</c>) is one of the parallelism tags, valid or not.</summary>
        public static bool IsParallelism(string tag)
        {
            var name = tag.TrimStart('@');
            var colon = name.IndexOf(':');
            var head = colon < 0 ? name : name.Substring(0, colon);
            return Is(head, Parallel) || Is(head, Sequential) || Is(head, Exclusive);
        }

        /// <summary>Parses a parallelism tag; <paramref name="error"/> says what is wrong when it returns false.</summary>
        public static bool TryParse(string tag, out ParallelSpec? spec, out string error)
        {
            spec = null;
            error = "";
            var name = tag.TrimStart('@');
            var parts = name.Split(':');

            if (parts.Length == 1 && Is(parts[0], Sequential)) { spec = new ParallelSpec(ParallelKind.Max, 1, null); return true; }
            if (parts.Length == 1 && Is(parts[0], Exclusive)) { spec = new ParallelSpec(ParallelKind.Exclusive, 0, null); return true; }

            if (Is(parts[0], Parallel))
            {
                if (parts.Length == 2 && Is(parts[1], "none")) { spec = new ParallelSpec(ParallelKind.Exclusive, 0, null); return true; }
                if (parts.Length == 3 && Is(parts[1], "max") && int.TryParse(parts[2], out var max) && max >= 1)
                {
                    spec = new ParallelSpec(ParallelKind.Max, max, null);
                    return true;
                }
                if (parts.Length == 3 && Is(parts[1], "group") && IsGroupName(parts[2]))
                {
                    spec = new ParallelSpec(ParallelKind.Group, 0, parts[2]);
                    return true;
                }
            }

            error = $"the parallelism tag @{name} is not valid: use @sequential, @exclusive, @parallel:max:<count> (count 1 or more), "
                + "@parallel:group:<name> (letters, digits, - and _) or @parallel:none";
            return false;
        }

        static bool Is(string value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

        internal static bool IsGroupName(string value)
            => value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
    }
}
