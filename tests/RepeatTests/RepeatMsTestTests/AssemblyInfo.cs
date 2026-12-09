using Microsoft.VisualStudio.TestTools.UnitTesting;

// Tests of one feature run at once, so that the gate of Ohirok.Repeat has something to hold back.
[assembly: Parallelize(Workers = 8, Scope = ExecutionScope.MethodLevel)]
