// Tests, not only test classes, run at once, so that the attributes of the plugin have something to hold back.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.All, MaxThreads = 8)]
