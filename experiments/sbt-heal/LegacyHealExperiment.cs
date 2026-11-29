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
            public void Build(uint count)
            {
                for (uint n = 1; n <= count; n++) { Allocate(); SetLeft(n, 0); SetRight(n, n < count ? n + 1 : 0); SetSize(n, count - n + 1); }
                Root = 1;
            }
            public int Height(uint node)
            {
                var h = 0; var level = new List<uint>(); if (node != 0) level.Add(node);
                while (level.Count > 0) { h++; var next = new List<uint>(); foreach (var c in level) { if (LeftOf(c) != 0) next.Add(LeftOf(c)); if (RightOf(c) != 0) next.Add(RightOf(c)); } level = next; }
                return h;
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
                if ((i & (i - 1)) == 0) _output.WriteLine($"after {i} attaches: height {tree.Height(tree.Root)} for {count + i}, limit {TreeBalanceTests.MaximumHeight(count + i)}");
            }
            var t2 = new Chain(2 * count + 2); t2.Build((uint)count);
            var random = new System.Random(1);
            for (var i = 1; i <= count; i++)
            {
                var key = (uint)random.Next(1, count + 1);
                t2.Detach(ref t2.Root, key); t2.Attach(ref t2.Root, key);
                if ((i & (i - 1)) == 0) _output.WriteLine($"after {i} random reinserts: height {t2.Height(t2.Root)}");
            }
        }
    }
}
