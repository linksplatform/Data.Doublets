using BenchmarkDotNet.Attributes;
using Platform.Data.Doublets.Memory;
using Platform.Data.Doublets.Memory.United.Generic;
using Platform.Memory;

namespace Platform.Data.Doublets.Benchmarks;

[MemoryDiagnoser]
public class SharedEndpointBenchmarks
{
    private const int BatchSize = 512;
    private readonly (ulong Shared, ulong Other)[] _batch = new (ulong, ulong)[BatchSize];
    private UnitedMemoryLinks<ulong> _links = null!;
    private ulong _marker;

    [Params(IndexTreeType.Default, IndexTreeType.SizeBalancedTree, IndexTreeType.RecursionlessSizeBalancedTree, IndexTreeType.SizedAndThreadedAVLBalancedTree)]
    public IndexTreeType Tree { get; set; }

    [Params(1_000, 10_000)]
    public int Usages { get; set; }

    [Params(true, false)]
    public bool SharedSource { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _links = new UnitedMemoryLinks<ulong>(new HeapResizableDirectMemory(), 1 << 20, new LinksConstants<ulong>(), Tree);
        _marker = _links.CreatePoint();
        for (var i = 0; i < Usages; i++)
        {
            AttachPair(_links.Create(), _links.Create());
        }
        for (var i = 0; i < _batch.Length; i++)
        {
            _batch[i] = (_links.Create(), _links.Create());
        }
    }

    [Benchmark(OperationsPerInvoke = BatchSize)]
    public void AttachSharedAndUnrelatedLinks()
    {
        foreach (var (shared, other) in _batch)
        {
            AttachPair(shared, other);
        }
    }

    // BenchmarkDotNet runs one batch per iteration with an iteration cleanup.
    [IterationCleanup]
    public void ResetBatch()
    {
        foreach (var (shared, other) in _batch)
        {
            _links.Update(shared, 0UL, 0UL);
            _links.Update(other, 0UL, 0UL);
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _links.Dispose();

    private void AttachPair(ulong shared, ulong other)
    {
        _links.Update(shared, SharedSource ? _marker : shared, SharedSource ? shared : _marker);
        _links.Update(other, other, other);
    }
}
