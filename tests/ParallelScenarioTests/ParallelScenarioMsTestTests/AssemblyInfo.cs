using Microsoft.VisualStudio.TestTools.UnitTesting;

// Tests run at once, so that the attributes of the plugin have something to hold back.
[assembly: Parallelize(Workers = 8, Scope = ExecutionScope.MethodLevel)]
