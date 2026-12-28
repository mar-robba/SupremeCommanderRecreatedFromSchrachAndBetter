// The devices share the processor's threads, and a driver's memory is large: one test at a time.
// A file of its own: Rts.Client.Tests links CpuDevice.cs, and an assembly attribute in a linked file made that whole suite serial too.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
