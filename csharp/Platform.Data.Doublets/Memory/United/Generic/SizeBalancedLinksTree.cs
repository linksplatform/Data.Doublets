using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Platform.Data.Doublets.Memory.United.Generic;

internal interface ISizeBalancedLinksNodes<T>
{
    ref T Left(T node);
    ref T Right(T node);
    T Size(T node);
    void SetSize(T node, T size);
    bool IsLeftOf(T first, T second);
    bool IsRightOf(T first, T second);
    void Clear(T node);
}

internal sealed class SizeBalancedLinksTree<T>(ISizeBalancedLinksNodes<T> nodes, bool recursive)
    where T : IUnsignedNumber<T>, IComparisonOperators<T, T, bool>
{
    private readonly Stack<(T Node, bool Left)>? _path = recursive ? null : new(32);
    private static readonly T Three = T.CreateChecked(3);

    internal void Attach(ref T root, T node) => Change(ref root, node, attach: true);

    internal void Detach(ref T root, T node) => Change(ref root, node, attach: false);

    private void Change(ref T root, T node, bool attach)
    {
        var depth = DepthLimit(root);
        if (TryChange(ref root, node, attach, depth))
        {
            return;
        }

        // Older stores can contain paths far deeper than a balanced tree. Repair
        // the index in place before retrying. The first descent has made no writes.
        Rebuild(ref root);
        if (!TryChange(ref root, node, attach, DepthLimit(root)))
        {
            throw new InvalidOperationException("The rebuilt index exceeded its depth limit.");
        }
    }

    private bool TryChange(ref T root, T node, bool attach, int depth)
    {
        if (_path is not { } path)
        {
            return TryChangeRecursively(ref root, node, attach, depth);
        }
        path.Clear();
        return TryChangeIteratively(ref root, node, attach, depth, path);
    }

    private bool TryChangeRecursively(ref T root, T node, bool attach, int depth)
    {
        if (root == T.Zero || (!attach && root == node))
        {
            return TryChangeRoot(ref root, node, attach, depth);
        }
        if (depth == 0)
        {
            return false;
        }
        ref var child = ref Child(root, GoesLeft(node, root, attach));
        if (!TryChangeRecursively(ref child, node, attach, depth - 1))
        {
            return false;
        }
        root = Balance(root);
        return true;
    }

    private bool TryChangeIteratively(ref T root, T node, bool attach, int depth, Stack<(T Node, bool Left)> path)
    {
        ref T current = ref root;
        while (current != T.Zero && (attach || current != node))
        {
            if (depth-- == 0)
            {
                return false;
            }
            var left = GoesLeft(node, current, attach);
            path.Push((current, left));
            current = ref Child(current, left);
        }
        if (!TryChangeRoot(ref current, node, attach, depth))
        {
            return false;
        }
        Unwind(path, 0, ref root);
        return true;
    }

    private bool TryChangeRoot(ref T root, T node, bool attach, int depth)
    {
        if (attach)
        {
            nodes.SetSize(node, T.One);
            root = node;
            return true;
        }
        if (root == T.Zero)
        {
            throw new InvalidOperationException("The link to detach is missing from the index.");
        }

        var left = nodes.Left(root);
        var right = nodes.Right(root);
        if (left == T.Zero || right == T.Zero)
        {
            nodes.Clear(root);
            root = left == T.Zero ? right : left;
            return true;
        }

        // Take the predecessor from the larger left subtree or the successor
        // from the right subtree. Only that subtree shrinks.
        var fromLeft = nodes.Size(left) > nodes.Size(right);
        ref var subtree = ref Child(root, fromLeft);
        T replacement;
        var extracted = _path is { } path
            ? TryExtractIteratively(ref subtree, !fromLeft, depth, path, out replacement)
            : TryExtractRecursively(ref subtree, !fromLeft, depth, out replacement);
        if (!extracted)
        {
            return false;
        }
        nodes.Left(replacement) = nodes.Left(root);
        nodes.Right(replacement) = nodes.Right(root);
        nodes.Clear(root);
        root = Balance(replacement);
        return true;
    }

    private bool TryExtractRecursively(ref T root, bool left, int depth, out T extracted)
    {
        ref var child = ref Child(root, left);
        if (child == T.Zero)
        {
            extracted = root;
            root = Child(root, !left);
            return true;
        }
        if (depth == 0)
        {
            extracted = T.Zero;
            return false;
        }
        if (!TryExtractRecursively(ref child, left, depth - 1, out extracted))
        {
            return false;
        }
        root = Balance(root);
        return true;
    }

    private bool TryExtractIteratively(ref T root, bool left, int depth, Stack<(T Node, bool Left)> path, out T extracted)
    {
        var originalDepth = path.Count;
        ref T current = ref root;
        while (Child(current, left) != T.Zero)
        {
            if (depth-- == 0)
            {
                extracted = T.Zero;
                return false;
            }
            path.Push((current, left));
            current = ref Child(current, left);
        }
        extracted = current;
        current = Child(current, !left);
        Unwind(path, originalDepth, ref root);
        return true;
    }

    private void Unwind(Stack<(T Node, bool Left)> path, int depth, ref T root)
    {
        // A frame owns the node whose children have already been updated.
        // The remaining parent frame (or the caller's root) owns its incoming edge.
        while (path.Count > depth)
        {
            var (node, _) = path.Pop();
            var balanced = Balance(node);
            if (path.Count > depth)
            {
                var (parent, left) = path.Peek();
                Child(parent, left) = balanced;
            }
            else
            {
                root = balanced;
            }
        }
    }

    private bool GoesLeft(T node, T root, bool attach)
    {
        if (nodes.IsLeftOf(node, root))
        {
            return true;
        }
        if (!attach && !nodes.IsRightOf(node, root))
        {
            throw new InvalidOperationException("Duplicate link found in the tree.");
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref T Child(T node, bool left) => ref (left ? ref nodes.Left(node) : ref nodes.Right(node));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T Size(T node) => node == T.Zero ? T.Zero : nodes.Size(node);

    private int DepthLimit(T root) => 3 * (1 + BitOperations.Log2(ulong.CreateTruncating(Size(root))));

    private T Balance(T root)
    {
        var left = nodes.Left(root);
        var right = nodes.Right(root);
        var leftSize = Size(left);
        var rightSize = Size(right);
        nodes.SetSize(root, leftSize + rightSize + T.One);

        // Weight is subtree size + 1. The (3, 2) weight-balanced tree bounds
        // support both insertion and deletion (Hirai and Yamamoto, JFP 2011).
        // Compare without multiplying so narrow link-address types cannot wrap.
        if (leftSize / Three > rightSize)
        {
            return RotateTowardHeavyChild(root, left, left: true);
        }
        if (rightSize / Three > leftSize)
        {
            return RotateTowardHeavyChild(root, right, left: false);
        }
        return root;
    }

    private T RotateTowardHeavyChild(T root, T child, bool left)
    {
        var inner = Size(Child(child, !left));
        var outer = Size(Child(child, left));
        if (inner > outer && inner - outer > outer)
        {
            Child(root, left) = Rotate(child, !left);
        }
        return Rotate(root, left);
    }

    private T Rotate(T root, bool left)
    {
        ref var edge = ref Child(root, left);
        var pivot = edge;
        ref var inner = ref Child(pivot, !left);
        edge = inner;
        inner = root;
        nodes.SetSize(root, Size(nodes.Left(root)) + Size(nodes.Right(root)) + T.One);
        nodes.SetSize(pivot, Size(nodes.Left(pivot)) + Size(nodes.Right(pivot)) + T.One);
        return pivot;
    }

    private void Rebuild(ref T root)
    {
        // Day–Stout–Warren: flatten the index to a sorted chain, then compress
        // it into a complete tree. Rotations preserve the count and node addresses.
        ref T edge = ref root;
        while (edge != T.Zero)
        {
            if (nodes.Left(edge) != T.Zero)
            {
                edge = Rotate(edge, left: true);
            }
            else
            {
                edge = ref nodes.Right(edge);
            }
        }

        var count = ulong.CreateTruncating(Size(root));
        var full = (1UL << BitOperations.Log2(count + 1)) - 1;
        Compress(ref root, count - full);
        while (full > 1)
        {
            full /= 2;
            Compress(ref root, full);
        }
    }

    private void Compress(ref T root, ulong count)
    {
        ref T edge = ref root;
        for (ulong i = 0; i < count; i++)
        {
            edge = Rotate(edge, left: false);
            edge = ref nodes.Right(edge);
        }
    }
}
