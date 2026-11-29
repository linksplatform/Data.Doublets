// Measures the height of the Collections.Methods C# size balanced trees for the hot/cold workload of issue #577.
// Copy into Platform.Collections.Methods.Tests of any Collections.Methods version and run
// dotnet test --filter HotColdHeights --logger "console;verbosity=detailed", see ../README.md.
using System;
using Xunit;
using Xunit.Abstractions;

namespace Platform.Collections.Methods.Tests
{
    public class HotColdHeights
    {
        private readonly ITestOutputHelper _output;
        public HotColdHeights(ITestOutputHelper output) => _output = output;

        private sealed class Recursive : SizeBalancedTree<uint>
        {
            public Recursive(int capacity) : base(capacity) { }
            public int Height(uint node) => node == 0 ? 0 : 1 + Math.Max(Height(GetLeftOrDefault(node)), Height(GetRightOrDefault(node)));
        }

        private sealed class Recursionless : RecursionlessSizeBalancedTree<uint>
        {
            public Recursionless(int capacity) : base(capacity) { }
            public int Height(uint node) => node == 0 ? 0 : 1 + Math.Max(Height(GetLeftOrDefault(node)), Height(GetRightOrDefault(node)));
        }

        private static int MaximumHeight(long count)
        {
            var (height, previous, current) = (0, 0L, 1L);
            while (current <= count)
            {
                (height, previous, current) = (height + 1, current, current + previous + 1);
            }
            return height;
        }

        [Theory]
        [InlineData(3u)]
        [InlineData(4u)]
        [InlineData(2048u)]
        public void Measure(uint hot)
        {
            var recursive = new Recursive((int)(2 * hot) + 2);
            var recursionless = new Recursionless((int)(2 * hot) + 2);
            // Nodes are their keys: allocate 1..2*hot first, then attach hot keys 1..hot alternately with cold keys hot+1..2*hot.
            for (uint i = 1; i <= 2 * hot; i++)
            {
                recursive.Allocate();
                recursionless.Allocate();
            }
            for (uint i = 1; i <= hot; i++)
            {
                foreach (var key in new[] { i, hot + i })
                {
                    recursive.Attach(ref recursive.Root, key);
                    recursionless.Attach(ref recursionless.Root, key);
                }
            }
            _output.WriteLine($"hot/cold {2 * hot} nodes, bound {MaximumHeight(2 * hot)}: SizeBalancedTree height {recursive.Height(recursive.Root)}, RecursionlessSizeBalancedTree height {recursionless.Height(recursionless.Root)}");
        }
    }
}
