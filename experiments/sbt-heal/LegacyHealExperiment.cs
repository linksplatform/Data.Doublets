using System;
using System.Collections.Generic;
using Xunit;
using Xunit.Abstractions;

namespace Platform.Collections.Methods.Tests
{
    public class LegacyHealExperiment
    {
        private readonly ITestOutputHelper _output;
        public LegacyHealExperiment(ITestOutputHelper output) => _output = output;

        private sealed class Chain : SizeBalancedTree<uint>
        {
            public Chain(int capacity) : base(capacity) { }

            // A chain of right children 1 -> 2 -> ... -> count, like an index written by version 0.7.3.
            public void Build(uint count)
            {
                for (uint node = 1; node <= count; node++)
                {
                    Allocate();
                    SetLeft(node, 0);
                    SetRight(node, node < count ? node + 1 : 0);
                    SetSize(node, count - node + 1);
                }
                Root = 1;
            }

            public int Height(uint node)
            {
                var height = 0;
                var level = new List<uint>();
                if (node != 0)
                {
                    level.Add(node);
                }
                while (level.Count > 0)
                {
                    height++;
                    var next = new List<uint>();
                    foreach (var current in level)
                    {
                        if (LeftOf(current) != 0)
                        {
                            next.Add(LeftOf(current));
                        }
                        if (RightOf(current) != 0)
                        {
                            next.Add(RightOf(current));
                        }
                    }
                    level = next;
                }
                return height;
            }
        }

        [Theory]
        [InlineData(256)]
        [InlineData(4096)]
        public void Heal(int count)
        {
            var tree = new Chain(2 * count + 2);
            tree.Build((uint)count);
            _output.WriteLine($"chain {count}: height {tree.Height(tree.Root)}, limit {TreeBalanceTests.MaximumHeight(count)}");
            // Append new keys (like new links) and report the height.
            for (var i = 1; i <= count; i++)
            {
                var key = (uint)(count + i);
                tree.Attach(ref tree.Root, key);
                if ((i & (i - 1)) == 0)
                {
                    _output.WriteLine($"after {i} attaches: height {tree.Height(tree.Root)} for {count + i}, limit {TreeBalanceTests.MaximumHeight(count + i)}");
                }
            }
            // Detach and attach random keys again.
            var reinserted = new Chain(2 * count + 2);
            reinserted.Build((uint)count);
            var random = new System.Random(1);
            for (var i = 1; i <= count; i++)
            {
                var key = (uint)random.Next(1, count + 1);
                reinserted.Detach(ref reinserted.Root, key);
                reinserted.Attach(ref reinserted.Root, key);
                if ((i & (i - 1)) == 0)
                {
                    _output.WriteLine($"after {i} random reinserts: height {reinserted.Height(reinserted.Root)}");
                }
            }
        }
    }
}
