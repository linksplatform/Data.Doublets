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

    [Theory]
    [InlineData(IndexTreeType.SizeBalancedTree, true)]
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
            var balanced = true;
            while (pending.TryPop(out var entry))
            {
                var (node, depth) = entry;
                Assert.InRange(node, 1UL, GetHeaderReference().AllocatedLinks);
                Assert.InRange(++visited, 1, count);
                ref var link = ref GetLinkReference(node);
                var left = source ? link.LeftAsSource : link.LeftAsTarget;
                var right = source ? link.RightAsSource : link.RightAsTarget;
                var leftSize = Size(left, source);
                var rightSize = Size(right, source);
                Assert.Equal(1 + leftSize + rightSize, Size(node, source));
                balanced &= leftSize / 3 <= rightSize && rightSize / 3 <= leftSize;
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
            var heightLimit = 2 * (BitOperations.Log2((uint)count) + 1);
            Assert.True(height <= heightLimit,
                $"The {(source ? "source" : "target")} index has height {height} for {count} links (limit {heightLimit}).");
            Assert.True(balanced, "Each child weight must be within a factor of three of its sibling's weight.");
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
