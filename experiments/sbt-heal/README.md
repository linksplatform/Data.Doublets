<!-- markdownlint-configure-file
{
  "MD043": {
    "headings": ["# Size balanced tree heights", "*"]
  }
}
-->

# Size balanced tree heights

Issue: <https://github.com/linksplatform/Data.Doublets/issues/577>

Upstream fix: <https://github.com/linksplatform/Collections.Methods/pull/116>

These programs measure the height of the Platform.Collections.Methods size
balanced trees before and after the upstream fix. The bound is the height of
the sparsest AVL tree, which is also the sparsest size balanced tree: the
smallest tree of height `h` has `m(h) = m(h-1) + m(h-2) + 1` nodes
(1, 2, 4, 7, 12, 20, 33, 54, ...).

## Python model

`sbt_model.py` models attach in Platform.Collections.Methods 0.7.3, which runs
`Maintain` only on every second attach, and Chen's algorithm. Hot keys (links
with the same source) alternate with cold keys (other links), so every hot key
lands on the turn that skips `Maintain`.

```sh
python3 experiments/sbt-heal/sbt_model.py
```

```text
0.7.3 (threshold) 4096 nodes: height 2049, hot subtree height 2048, bound 16
Chen              4096 nodes: height   13, hot subtree height   12, bound 16
```

## C# trees

Copy `csharp/HotColdHeights.cs` into `csharp/Platform.Collections.Methods.Tests`
of a Collections.Methods checkout and run:

```sh
DOTNET_ROLL_FORWARD=Major dotnet test --filter HotColdHeights \
  --logger "console;verbosity=detailed"
```

| Nodes | Bound | 0.7.3 recursive | 0.7.3 recursionless | Fixed |
| ----: | ----: | --------------: | ------------------: | ----: |
|     6 |     3 |               4 |                   3 |     3 |
|     8 |     4 |               5 |                   4 |     4 |
| 4,096 |    16 |           2,049 |                  17 |    13 |

## C++ trees

`cpp/heights.cpp` also measures detach. Build it from `cpp` of a
Collections.Methods checkout. The test trees need the public `LeftOf` and
`RightOf` of the fix; to measure the old trees, put a directory with the old
`Platform.Collections.Methods` headers first on the include path.

```sh
g++ -std=c++20 -O2 -I"$GTEST/include" -I"$INTERFACES" \
  -IPlatform.Collections.Methods -IPlatform.Collections.Methods.Tests \
  "$DOUBLETS/experiments/sbt-heal/cpp/heights.cpp" -o heights && ./heights
```

The workloads are: attach `1..4096` and then detach every node except the
path from the root to key 1 (path), attach hot and cold keys alternately
(hot/cold), and attach `1..4096` and then detach `1..4032` (detach).

| Workload | Bound | Old recursive | Old recursionless | Fixed | AVL |
| -------- | ----: | ------------: | ----------------: | ----: | --: |
| path     | 5     | 12 (12 nodes) | 5 (18 nodes)      | 4     | 4   |
| hot/cold | 18    | 14            | 19                | 14    | 14  |
| detach   | 8     | 7             | 8                 | 7     | 7   |

## Trees stored by older versions

Copy `LegacyHealExperiment.cs` into the Collections.Methods C# tests; it uses
`TreeBalanceTests.MaximumHeight` from the fix. It builds a 256 or 4,096 node
chain directly in memory, like an index written by 0.7.3, and prints the height
while new keys are attached or random keys are inserted again. The first
operation that passes more nodes than the bound rebuilds the chain once.

```text
chain 4096: height 4096, limit 16
after 1 attaches: height 13 for 4097, limit 16
after 4096 attaches: height 14 for 8192, limit 18
after 4096 random reinserts: height 13
chain 256: height 256, limit 11
after 1 attaches: height 9 for 257, limit 11
after 256 attaches: height 10 for 512, limit 12
```
