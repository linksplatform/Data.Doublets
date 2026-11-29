# Size balanced tree experiments for issue #577

Programs that measure the height of the Platform.Collections.Methods size balanced trees before and after
linksplatform/Collections.Methods#116. The bound is the height of the sparsest AVL (and size balanced) tree:
the smallest tree of height `h` has `m(h) = m(h-1) + m(h-2) + 1` nodes (1, 2, 4, 7, 12, 20, 33, 54, …).

## `sbt_model.py` — why links that share a source degenerate

A small Python model of attach in Platform.Collections.Methods 0.7.3 (`Maintain` only on every second attach) and of Chen's algorithm.
Hot keys (links with the same source) are attached alternately with cold keys (other links), so every hot key lands on the turn
that skips `Maintain`.

```
python3 experiments/sbt-heal/sbt_model.py
0.7.3 (threshold)   4096 nodes: height  2049, hot subtree height  2048, bound 16
Chen                4096 nodes: height    13, hot subtree height    12, bound 16
```

## `csharp/HotColdHeights.cs` — the same workload on the real C# classes

Copy it into `csharp/Platform.Collections.Methods.Tests` of a Collections.Methods checkout and run
`DOTNET_ROLL_FORWARD=Major dotnet test --filter HotColdHeights --logger "console;verbosity=detailed"`.

| nodes | bound | 0.7.3 recursive | 0.7.3 recursionless | #116 (both) |
| --- | --- | --- | --- | --- |
| 6 | 3 | 4 | 3 | 3 |
| 8 | 4 | 5 | 4 | 4 |
| 4,096 | 16 | 2,049 | 17 | 13 |

## `cpp/heights.cpp` — the C++ trees, including detach

Build from `cpp` of a Collections.Methods checkout (the test trees in `Platform.Collections.Methods.Tests/Trees.h` need the public
`LeftOf`/`RightOf` of #116; to measure the old headers, pass an include directory with the old `Platform.Collections.Methods` headers
first):

```
g++ -std=c++20 -O2 -I<gtest>/include -I<Platform.Interfaces> -IPlatform.Collections.Methods -IPlatform.Collections.Methods.Tests \
    <Data.Doublets>/experiments/sbt-heal/cpp/heights.cpp -o heights && ./heights
```

| workload | bound | old recursive | old recursionless | #116 (both) | AVL |
| --- | --- | --- | --- | --- | --- |
| attach `1..4096`, detach all but the path to key 1 | 5 for 12 nodes | 12 nodes, height 12 | 18 nodes, height 5 | 12 nodes, height 4 | 12 nodes, height 4 |
| hot/cold, 8,192 nodes | 18 | 14 | 19 | 14 | 14 |
| attach `1..4096`, detach `1..4032` | 8 for 64 nodes | 7 | 8 | 7 | 7 |

## `LegacyHealExperiment.cs` — trees stored by older versions

Copy it into the Collections.Methods C# tests (it uses `TreeBalanceTests.MaximumHeight` from #116). It builds a 256 or 4,096 node
chain directly in memory, like an index written by 0.7.3, and prints the height while new keys are attached or random keys are
re-inserted. With #116 the first operation that passes more nodes than the bound rebuilds the chain once, and the height stays
within the bound afterwards.

```
chain 4096: height 4096, limit 16
after 1 attaches: height 13 for 4097, limit 16
after 4096 attaches: height 14 for 8192, limit 18
after 4096 random reinserts: height 13
chain 256: height 256, limit 11
after 1 attaches: height 9 for 257, limit 11
after 256 attaches: height 10 for 512, limit 12
```
