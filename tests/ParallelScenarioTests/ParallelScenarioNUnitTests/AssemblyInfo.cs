using NUnit.Framework;

// Tests run at once, so that the attributes of the plugin have something to hold back.
[assembly: Parallelizable(ParallelScope.All)]
[assembly: LevelOfParallelism(8)]
