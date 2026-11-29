using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Platform.Data.Doublets.Memory;
using Platform.Data.Doublets.Memory.United.Generic;
using Platform.Memory;
using Xunit;

namespace Platform.Data.Doublets.Tests;

public class UnitedIndexBalanceTests
{
    [Theory(Timeout = 10000)]
    [InlineData(IndexTreeType.Default, true)]
    [InlineData(IndexTreeType.Default, false)]
    [InlineData(IndexTreeType.SizeBalancedTree, true)]
    [InlineData(IndexTreeType.SizeBalancedTree, false)]
    [InlineData(IndexTreeType.RecursionlessSizeBalancedTree, true)]
    [InlineData(IndexTreeType.RecursionlessSizeBalancedTree, false)]
    public void InterleavedSharedEndpointsKeepBothIndexesShallow(IndexTreeType tree, bool sharedSource)
    {
        const int count = 2048;
        var cancellation = TestContext.Current.CancellationToken;
        using var links = new InspectableLinks(tree);
        links.CheckSelectedMethods(tree);
        var marker = links.CreatePoint();
        var members = new ulong[count];
        for (var i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var member = links.Create();
            links.Update(member, sharedSource ? marker : member, sharedSource ? member : marker);
            members[i] = member;
            // Alternating with a different key range puts the shared endpoint on one insert parity.
            links.CreatePoint();
        }

        links.CheckIndex(source: true, 2 * count + 1);
        links.CheckIndex(source: false, 2 * count + 1);

        // Remove one key range from each index. Check balancing after deletes without
        // insertions into those indexes to hide any loss of balance.
        foreach (var member in members)
        {
            cancellation.ThrowIfCancellationRequested();
            links.Update(member, 0UL, 0UL);
            links.Delete(member);
        }
        links.CheckIndex(source: true, count + 1);
        links.CheckIndex(source: false, count + 1);

        foreach (var _ in members)
        {
            cancellation.ThrowIfCancellationRequested();
            var member = links.Create();
            var source = sharedSource ? marker : member;
            var target = sharedSource ? member : marker;
            links.Update(member, source, target);
            Assert.Equal(member, links.SearchOrDefault(source, target));
        }
        var any = links.Constants.Any;
        Assert.Equal((ulong)count + 1, links.Count(any, sharedSource ? marker : any, sharedSource ? any : marker));
        links.CheckIndex(source: true, 2 * count + 1);
        links.CheckIndex(source: false, 2 * count + 1);
    }

    // Maintain of a size balanced tree relies on the properties already holding below a node, so it cannot repair
    // an index written by an older version. The first operation that finds a too long path rebuilds the index.
    [Theory]
    [InlineData(IndexTreeType.Default, true)]
    [InlineData(IndexTreeType.Default, false)]
    [InlineData(IndexTreeType.SizeBalancedTree, true)]
    [InlineData(IndexTreeType.SizeBalancedTree, false)]
    [InlineData(IndexTreeType.RecursionlessSizeBalancedTree, true)]
    [InlineData(IndexTreeType.RecursionlessSizeBalancedTree, false)]
    public void ReopenedDeepIndexesAreRepairedOnMutation(IndexTreeType tree, bool attach)
    {
        const int count = 256;
        var filename = Path.GetTempFileName();
        try
        {
            using (var links = new InspectableLinks(tree, new FileMappedResizableDirectMemory(filename, 4096)))
            {
                for (var i = 0; i < count; i++)
                {
                    links.CreatePoint();
                }
                links.WriteLegacyChain(count);
            }

            using var reopened = new InspectableLinks(tree, new FileMappedResizableDirectMemory(filename, 4096));
            Assert.Equal((ulong)count, reopened.SearchOrDefault((ulong)count, (ulong)count));
            if (attach)
            {
                Assert.Equal((ulong)count + 1, reopened.CreatePoint());
            }
            else
            {
                reopened.Update((ulong)count, 0UL, 0UL);
                reopened.Delete((ulong)count);
            }
            var expectedCount = attach ? count + 1 : count - 1;
            reopened.CheckIndex(source: true, expectedCount);
            reopened.CheckIndex(source: false, expectedCount);
            for (var i = 1UL; i <= (ulong)expectedCount; i++)
            {
                Assert.Equal(i, reopened.SearchOrDefault(i, i));
            }
        }
        finally
        {
            File.Delete(filename);
        }
    }

    private sealed class InspectableLinks(IndexTreeType tree, IResizableDirectMemory memory)
        : UnitedMemoryLinks<ulong>(memory, 4096, new LinksConstants<ulong>(), tree)
    {
        public InspectableLinks(IndexTreeType tree) : this(tree, new HeapResizableDirectMemory()) { }

        public void CheckSelectedMethods(IndexTreeType indexTree)
        {
            if (indexTree == IndexTreeType.RecursionlessSizeBalancedTree)
            {
                Assert.IsType<LinksSourcesRecursionlessSizeBalancedTreeMethods<ulong>>(SourcesTreeMethods);
                Assert.IsType<LinksTargetsRecursionlessSizeBalancedTreeMethods<ulong>>(TargetsTreeMethods);
            }
        }

        public void WriteLegacyChain(ulong count)
        {
            GetHeaderReference().RootAsSource = 1;
            GetHeaderReference().RootAsTarget = 1;
            for (var node = 1UL; node <= count; node++)
            {
                ref var link = ref GetLinkReference(node);
                link.LeftAsSource = link.LeftAsTarget = 0;
                link.RightAsSource = link.RightAsTarget = node < count ? node + 1 : 0;
                link.SizeAsSource = link.SizeAsTarget = count - node + 1;
            }
        }

        public void CheckIndex(bool source, int count)
        {
            var root = source ? GetHeaderReference().RootAsSource : GetHeaderReference().RootAsTarget;
            Assert.Equal((ulong)count, Size(root, source));
            var pending = new Stack<(ulong Node, int Depth)>();
            pending.Push((root, 1));
            var height = 0;
            var visited = 0;
            while (pending.TryPop(out var entry))
            {
                var (node, depth) = entry;
                Assert.InRange(node, 1UL, GetHeaderReference().AllocatedLinks);
                Assert.InRange(++visited, 1, count);
                var left = Left(node, source);
                var right = Right(node, source);
                var leftSize = Size(left, source);
                var rightSize = Size(right, source);
                Assert.Equal(1 + leftSize + rightSize, Size(node, source));
                // Size balanced tree properties (Chen, 2007): each subtree is at least as large as both subtrees of its sibling.
                Assert.True(leftSize >= Size(Left(right, source), source) && leftSize >= Size(Right(right, source), source)
                    && rightSize >= Size(Left(left, source), source) && rightSize >= Size(Right(left, source), source),
                    $"Link {node} breaks the size balanced tree properties of the {(source ? "source" : "target")} index.");
                if (left != 0)
                {
                    pending.Push((left, depth + 1));
                }
                if (right != 0)
                {
                    pending.Push((right, depth + 1));
                }
                height = Math.Max(height, depth);
            }
            Assert.Equal(count, visited);
            var heightLimit = MaximumHeight(count);
            Assert.True(height <= heightLimit,
                $"The {(source ? "source" : "target")} index has height {height} for {count} links (limit {heightLimit}).");
        }

        /// <summary>
        /// The largest height of an AVL tree or a size balanced tree with the specified number of nodes (about 1.44 * log2(count)).
        /// The sparsest such tree with h levels has m(h) = m(h - 1) + m(h - 2) + 1 nodes, where m(0) = 0 and m(1) = 1.
        /// </summary>
        private static int MaximumHeight(int count)
        {
            var height = 0;
            long previous = 0, current = 1;
            while (current <= count)
            {
                height++;
                (previous, current) = (current, current + previous + 1);
            }
            return height;
        }

        private ulong Left(ulong node, bool source)
        {
            if (node == 0)
            {
                return 0;
            }
            ref var link = ref GetLinkReference(node);
            return source ? link.LeftAsSource : link.LeftAsTarget;
        }

        private ulong Right(ulong node, bool source)
        {
            if (node == 0)
            {
                return 0;
            }
            ref var link = ref GetLinkReference(node);
            return source ? link.RightAsSource : link.RightAsTarget;
        }

        private ulong Size(ulong node, bool source)
        {
            if (node == 0)
            {
                return 0;
            }
            Assert.InRange(node, 1UL, GetHeaderReference().AllocatedLinks);
            ref var link = ref GetLinkReference(node);
            return source ? link.SizeAsSource : link.SizeAsTarget;
        }
    }
}
