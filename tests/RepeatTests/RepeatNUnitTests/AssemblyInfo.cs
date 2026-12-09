using NUnit.Framework;

// Tests of one feature run at once, so that the gate of Ohirok.Repeat has something to hold back.
[assembly: Parallelizable(ParallelScope.All)]
[assembly: LevelOfParallelism(8)]
