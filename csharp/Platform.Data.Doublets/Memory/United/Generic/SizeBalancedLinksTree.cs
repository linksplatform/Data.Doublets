using System;
using System.Numerics;

namespace Platform.Data.Doublets.Memory.United.Generic;

/// <summary>
///     <para>
///         The node storage of a united index tree, as seen by <see cref="SizeBalancedLinksTree{T}"/>.
///     </para>
///     <para>
///         Хранилище узлов дерева индекса объединённого хранилища, как его видит <see cref="SizeBalancedLinksTree{T}"/>.
///     </para>
/// </summary>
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

/// <summary>
///     <para>
///         Attach and detach of the size balanced tree (Chen Qifeng, "Size Balanced Tree", 2007) for the united index trees.
///     </para>
///     <para>
///         Присоединение и отсоединение дерева, сбалансированного по размеру (Чэнь Цифэн, «Size Balanced Tree», 2007), для деревьев индексов объединённого хранилища.
///     </para>
/// </summary>
/// <remarks>
///     <para>
///         This is a temporary copy of <c>RecursionlessSizeBalancedTreeMethods</c> from the fix in linksplatform/Collections.Methods
///         (https://github.com/linksplatform/Collections.Methods/issues/115, https://github.com/linksplatform/Collections.Methods/pull/116).
///         Platform.Collections.Methods 0.7.3 runs <c>Maintain</c> only on every second attach and never on detach, so links that share
///         a source or a target build long paths. Delete this file and the <c>AttachCore</c>/<c>DetachCore</c> overrides once a release
///         with the fix (0.8.0) is referenced.
///     </para>
///     <para>
///         Every node <c>t</c> keeps the size balanced tree properties
///         <c>size(t.left) ≥ size(t.right.left), size(t.right.right)</c> and <c>size(t.right) ≥ size(t.left.left), size(t.left.right)</c>,
///         so a tree with <c>n</c> nodes is at most about <c>1.44 · log2(n)</c> levels high, the same bound as an AVL tree.
///         The recursive and the recursionless index trees both use this code, because the upstream versions build identical trees.
///     </para>
///     <para>
///         <c>Maintain</c> relies on the properties already holding below a node, so it cannot repair an index written by an older version.
///         An operation whose path is longer than <see cref="GetMaximumBalancedHeight"/> allows proves such an index, and the index is then rebuilt once.
///     </para>
/// </remarks>
internal sealed class SizeBalancedLinksTree<T>(ISizeBalancedLinksNodes<T> nodes)
    where T : IUnsignedNumber<T>, IComparisonOperators<T, T, bool>
{
    /// <summary>A position in the tree (the root when <c>Parent</c> is zero) and the side that may have become too heavy there.</summary>
    private readonly record struct Step(T Parent, bool IsLeft, bool LeftMayBeHeavy);

    private Step[] _path = new Step[64];
    private int _pathLength;
    private Step[] _maintenance = new Step[64];

    internal void Attach(ref T root, T node)
    {
        var size = SizeOrZero(root);
        _pathLength = 0;
        var parent = T.Zero;
        var isLeft = false;
        ref T current = ref root;
        while (current != T.Zero)
        {
            nodes.SetSize(current, nodes.Size(current) + T.One);
            var goLeft = nodes.IsLeftOf(node, current);
            // The subtree that grows may become too heavy.
            PushPath(new Step(parent, isLeft, goLeft));
            parent = current;
            isLeft = goLeft;
            current = ref goLeft ? ref nodes.Left(current) : ref nodes.Right(current);
        }
        nodes.SetSize(node, T.One);
        current = node;
        var passed = _pathLength;
        MaintainPath(ref root, 0);
        RebuildIfDeeperThanBalanced(ref root, passed, size);
    }

    internal void Detach(ref T root, T node)
    {
        var size = SizeOrZero(root);
        _pathLength = 0;
        var parent = T.Zero;
        var isLeft = false;
        while (true)
        {
            var current = Position(ref root, parent, isLeft);
            if (current == T.Zero)
            {
                throw new InvalidOperationException($"The node {node} is not in the tree.");
            }
            bool goLeft;
            if (nodes.IsLeftOf(node, current))
            {
                goLeft = true;
            }
            else if (nodes.IsRightOf(node, current))
            {
                goLeft = false;
            }
            else if (current != node)
            {
                throw new InvalidOperationException("Duplicate link found in the tree.");
            }
            else
            {
                break;
            }
            // The other subtree may become too heavy when this one shrinks.
            PushPath(new Step(parent, isLeft, !goLeft));
            parent = current;
            isLeft = goLeft;
        }
        // Sizes are decremented only after the node is found, so a failed search leaves the tree intact.
        for (var i = 0; i < _pathLength; i++)
        {
            var ancestor = Position(ref root, _path[i].Parent, _path[i].IsLeft);
            nodes.SetSize(ancestor, nodes.Size(ancestor) - T.One);
        }
        var ancestors = _pathLength;
        // The node itself and, if it has two children, its replacement.
        var passed = ancestors + 1;
        var left = nodes.Left(node);
        var right = nodes.Right(node);
        if (left != T.Zero && right != T.Zero)
        {
            // Replace the node with its neighbour from the larger subtree, so that the smaller subtree does not shrink.
            var fromLeft = nodes.Size(left) > nodes.Size(right);
            var replacementParent = node;
            var replacementIsLeft = fromLeft;
            var replacement = fromLeft ? left : right;
            while (true)
            {
                var next = fromLeft ? nodes.Right(replacement) : nodes.Left(replacement);
                if (next == T.Zero)
                {
                    break;
                }
                nodes.SetSize(replacement, nodes.Size(replacement) - T.One);
                PushPath(new Step(replacementParent, replacementIsLeft, fromLeft));
                replacementParent = replacement;
                replacementIsLeft = !fromLeft;
                replacement = next;
            }
            passed = _pathLength + 2;
            Position(ref root, replacementParent, replacementIsLeft) = fromLeft ? nodes.Left(replacement) : nodes.Right(replacement);
            MaintainPath(ref root, ancestors);
            nodes.Left(replacement) = nodes.Left(node);
            nodes.Right(replacement) = nodes.Right(node);
            nodes.SetSize(replacement, nodes.Size(node) - T.One);
            Position(ref root, parent, isLeft) = replacement;
            nodes.Clear(node);
            Maintain(ref root, new Step(parent, isLeft, !fromLeft));
        }
        else
        {
            Position(ref root, parent, isLeft) = left != T.Zero ? left : right;
            nodes.Clear(node);
        }
        MaintainPath(ref root, 0);
        RebuildIfDeeperThanBalanced(ref root, passed, size);
    }

    /// <summary>
    ///     <para>
    ///         Rebuilds the tree if the path of an operation passed more nodes than any size balanced tree of the size before the operation has levels.
    ///         Only trees built by other code have such paths, for example indexes written by Platform.Collections.Methods 0.7.3.
    ///     </para>
    ///     <para>
    ///         Перестраивает дерево, если путь операции прошёл больше узлов, чем уровней в любом дереве, сбалансированном по размеру, с размером до операции.
    ///         Такие пути есть только у деревьев, построенных другим кодом, например у индексов, записанных Platform.Collections.Methods 0.7.3.
    ///     </para>
    /// </summary>
    private void RebuildIfDeeperThanBalanced(ref T root, int passed, T size)
    {
        if (passed > GetMaximumBalancedHeight(size))
        {
            RebuildComplete(ref root);
        }
    }

    /// <summary>
    ///     <para>
    ///         The largest number of levels of a size balanced tree or an AVL tree with the specified number of nodes, about <c>1.44 · log2(size)</c>.
    ///         The sparsest such tree with <c>h</c> levels has <c>m(h) = m(h - 1) + m(h - 2) + 1</c> nodes, where <c>m(0) = 0</c> and <c>m(1) = 1</c>.
    ///     </para>
    ///     <para>
    ///         Наибольшее число уровней дерева, сбалансированного по размеру, или АВЛ-дерева с указанным числом узлов, примерно <c>1.44 · log2(size)</c>.
    ///     </para>
    /// </summary>
    internal static int GetMaximumBalancedHeight(T size)
    {
        var count = ulong.CreateSaturating(size);
        var height = 0;
        ulong previous = 0, current = 1;
        while (current <= count)
        {
            height++;
            if (current > ulong.MaxValue - previous - 1)
            {
                break;
            }
            (previous, current) = (current, current + previous + 1);
        }
        return height;
    }

    /// <summary>
    ///     <para>
    ///         Rebuilds the subtree into a complete binary tree with rotations only (Day–Stout–Warren), in linear time and without extra memory.
    ///         The last level is filled from the left, so the result is also a size balanced tree.
    ///     </para>
    ///     <para>
    ///         Перестраивает поддерево в полное двоичное дерево только поворотами (Дэй–Стаут–Уоррен) за линейное время и без дополнительной памяти.
    ///     </para>
    /// </summary>
    private void RebuildComplete(ref T root)
    {
        if (root == T.Zero)
        {
            return;
        }
        // Turn the tree into a vine: a path of right children in key order.
        ref T position = ref root;
        while (position != T.Zero)
        {
            if (nodes.Left(position) != T.Zero)
            {
                RightRotate(ref position);
            }
            else
            {
                position = ref nodes.Right(position);
            }
        }
        // Fold the vine: first the nodes of the incomplete last level, then halve the rest until one node is left.
        var size = ulong.CreateTruncating(nodes.Size(root));
        var lastLevel = size + 1 - (1UL << BitOperations.Log2(size + 1));
        Fold(ref root, lastLevel);
        var vine = size - lastLevel;
        while (vine > 1)
        {
            vine /= 2;
            Fold(ref root, vine);
        }
    }

    private void Fold(ref T root, ulong rotations)
    {
        ref T position = ref root;
        for (ulong i = 0; i < rotations; i++)
        {
            LeftRotate(ref position);
            position = ref nodes.Right(position);
        }
    }

    private ref T Position(ref T root, T parent, bool isLeft)
    {
        if (parent == T.Zero)
        {
            return ref root;
        }
        return ref isLeft ? ref nodes.Left(parent) : ref nodes.Right(parent);
    }

    private void PushPath(Step step)
    {
        if (_pathLength == _path.Length)
        {
            Array.Resize(ref _path, _path.Length * 2);
        }
        _path[_pathLength++] = step;
    }

    private void MaintainPath(ref T root, int length)
    {
        while (_pathLength > length)
        {
            Maintain(ref root, _path[--_pathLength]);
        }
    }

    /// <summary>
    ///     <para><c>Maintain</c> of the paper: the pending steps run in the same order as its recursive calls.</para>
    ///     <para><c>Maintain</c> из статьи: отложенные шаги выполняются в том же порядке, что и его рекурсивные вызовы.</para>
    /// </summary>
    private void Maintain(ref T root, Step step)
    {
        var count = 0;
        _maintenance[count++] = step;
        while (count > 0)
        {
            step = _maintenance[--count];
            ref var position = ref Position(ref root, step.Parent, step.IsLeft);
            if (!Rotate(ref position, step.LeftMayBeHeavy))
            {
                continue;
            }
            if (count + 4 > _maintenance.Length)
            {
                Array.Resize(ref _maintenance, _maintenance.Length * 2);
            }
            var top = position;
            // Pushed in reverse order: maintain the left child, then the right child, then the position for each side.
            _maintenance[count++] = step with { LeftMayBeHeavy = true };
            _maintenance[count++] = step with { LeftMayBeHeavy = false };
            _maintenance[count++] = new Step(top, false, false);
            _maintenance[count++] = new Step(top, true, true);
        }
    }

    private bool Rotate(ref T root, bool leftMayBeHeavy)
    {
        if (root == T.Zero)
        {
            return false;
        }
        if (leftMayBeHeavy)
        {
            var left = nodes.Left(root);
            if (left == T.Zero)
            {
                return false;
            }
            var rightSize = SizeOrZero(nodes.Right(root));
            if (SizeOrZero(nodes.Left(left)) > rightSize)
            {
                RightRotate(ref root);
                return true;
            }
            if (SizeOrZero(nodes.Right(left)) > rightSize)
            {
                LeftRotate(ref nodes.Left(root));
                RightRotate(ref root);
                return true;
            }
            return false;
        }
        var right = nodes.Right(root);
        if (right == T.Zero)
        {
            return false;
        }
        var leftSize = SizeOrZero(nodes.Left(root));
        if (SizeOrZero(nodes.Right(right)) > leftSize)
        {
            LeftRotate(ref root);
            return true;
        }
        if (SizeOrZero(nodes.Left(right)) > leftSize)
        {
            RightRotate(ref nodes.Right(root));
            LeftRotate(ref root);
            return true;
        }
        return false;
    }

    private void LeftRotate(ref T root)
    {
        var right = nodes.Right(root);
        nodes.Right(root) = nodes.Left(right);
        nodes.Left(right) = root;
        nodes.SetSize(right, nodes.Size(root));
        nodes.SetSize(root, SizeOrZero(nodes.Left(root)) + SizeOrZero(nodes.Right(root)) + T.One);
        root = right;
    }

    private void RightRotate(ref T root)
    {
        var left = nodes.Left(root);
        nodes.Left(root) = nodes.Right(left);
        nodes.Right(left) = root;
        nodes.SetSize(left, nodes.Size(root));
        nodes.SetSize(root, SizeOrZero(nodes.Left(root)) + SizeOrZero(nodes.Right(root)) + T.One);
        root = left;
    }

    private T SizeOrZero(T node) => node == T.Zero ? T.Zero : nodes.Size(node);
}
