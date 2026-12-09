using System.Collections.Concurrent;
using Reqnroll;

namespace ParallelScenarioTests;

/// <summary>Counts what runs at the same time, in the whole test run and per key (scenario title, group tag).</summary>
static class Running
{
    static int _all;
    static readonly ConcurrentDictionary<string, int> Counters = new();

    public static Dictionary<string, int> Hold(IReadOnlyCollection<string> keys, out int peakAll, Action sample)
    {
        peakAll = Interlocked.Increment(ref _all);
        var peaks = keys.ToDictionary(key => key, key => Counters.AddOrUpdate(key, 1, (_, value) => value + 1));
        sample();
        peakAll = Math.Max(peakAll, Volatile.Read(ref _all));
        foreach (var key in keys)
            peaks[key] = Math.Max(peaks[key], Counters[key]);
        return peaks;
    }

    public static void Sample(ref int peakAll, Dictionary<string, int> peaks)
    {
        peakAll = Math.Max(peakAll, Volatile.Read(ref _all));
        foreach (var key in peaks.Keys.ToArray())
            peaks[key] = Math.Max(peaks[key], Counters[key]);
    }

    public static void Release(IReadOnlyCollection<string> keys)
    {
        foreach (var key in keys)
            Counters.AddOrUpdate(key, 0, (_, value) => value - 1);
        Interlocked.Decrement(ref _all);
    }
}

[Binding]
public class ParallelScenarioSteps(ScenarioContext scenarioContext)
{
    const string GroupTag = "parallel:group:";

    string RunKey => "scenario:" + scenarioContext.ScenarioInfo.Title;

    [When("the scenario works for a moment")]
    public async Task WorksForAMoment()
    {
        var keys = new List<string> { RunKey };
        keys.AddRange(scenarioContext.ScenarioInfo.Tags
            .Where(tag => tag.StartsWith(GroupTag, StringComparison.OrdinalIgnoreCase))
            .Select(tag => "group:" + tag.Substring(GroupTag.Length)));

        var peaks = Running.Hold(keys, out var peakAll, () => { });
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(60);
            Running.Sample(ref peakAll, peaks);
        }
        Running.Release(keys);

        scenarioContext["peakAll"] = peakAll;
        scenarioContext["peaks"] = peaks;
    }

    [Then("it ran alone")]
    public void RanAlone()
    {
        var peakAll = (int)scenarioContext["peakAll"];
        if (peakAll != 1)
            throw new InvalidOperationException($"Expected nothing else to run at the same time, but {peakAll} scenarios ran together.");
    }

    [Then("at most {int} of its runs ran together")]
    public void RunsRanTogether(int most) => AtMost(RunKey, most, "runs of this scenario");

    [Then("at most {int} scenarios of the group {string} ran together")]
    public void GroupRanTogether(int most, string group) => AtMost("group:" + group, most, $"scenarios of the group {group}");

    void AtMost(string key, int most, string what)
    {
        var peaks = (Dictionary<string, int>)scenarioContext["peaks"];
        if (peaks[key] > most)
            throw new InvalidOperationException($"Expected at most {most} {what} at the same time, but {peaks[key]} ran together.");
    }
}
