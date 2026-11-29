"""
Model of the size balanced tree attach in Platform.Collections.Methods 0.7.3 and of Chen's algorithm.

Shows why the skip-every-second-attach threshold degenerates the trees of issue #577:
hot keys (links sharing one source) and cold keys (unrelated links) are attached alternately,
so every hot attach falls on the turn that skips Maintain and the hot range is never rebalanced.

Usage: python3 sbt_model.py [hot_count]
"""

import sys

sys.setrecursionlimit(100000)


class Node:
    __slots__ = ("key", "left", "right", "size")

    def __init__(self, key):
        """Create a leaf with the key."""
        self.key, self.left, self.right, self.size = key, None, None, 1


def size(node):
    return node.size if node else 0


def fix(node):
    node.size = size(node.left) + size(node.right) + 1


def rotate_right(root):
    left = root.left
    root.left, left.right = left.right, root
    left.size = root.size
    fix(root)
    return left


def rotate_left(root):
    right = root.right
    root.right, right.left = right.left, root
    right.size = root.size
    fix(root)
    return right


def maintain(root, left_may_be_heavy):
    """Chen's Maintain(t, flag)."""
    if root is None:
        return root
    if left_may_be_heavy:
        if root.left is None:
            return root
        if size(root.left.left) > size(root.right):
            root = rotate_right(root)
        elif size(root.left.right) > size(root.right):
            root.left = rotate_left(root.left)
            root = rotate_right(root)
        else:
            return root
    else:
        if root.right is None:
            return root
        if size(root.right.right) > size(root.left):
            root = rotate_left(root)
        elif size(root.right.left) > size(root.left):
            root.right = rotate_right(root.right)
            root = rotate_left(root)
        else:
            return root
    root.left = maintain(root.left, True)
    root.right = maintain(root.right, False)
    root = maintain(root, False)
    root = maintain(root, True)
    return root


def attach(root, key, run_maintain):
    if root is None:
        return Node(key)
    root.size += 1
    if key < root.key:
        root.left = attach(root.left, key, run_maintain)
        return maintain(root, True) if run_maintain else root
    root.right = attach(root.right, key, run_maintain)
    return maintain(root, False) if run_maintain else root


def height(node):
    return 1 + max(height(node.left), height(node.right)) if node else 0


def maximum_height(count):
    """Largest height of a size balanced (or AVL) tree with count nodes: m(h) = m(h-1) + m(h-2) + 1."""
    h, previous, current = 0, 0, 1
    while current <= count:
        h, previous, current = h + 1, current, current + previous + 1
    return h


def build(keys, threshold):
    root, attach_count = None, 0
    for key in keys:
        attach_count += 1
        # 0.7.3: Maintain runs only when attachCount > maintainThreashold (1), then the counter is reset.
        run = attach_count > 1 if threshold else True
        root = attach(root, key, run)
        if threshold and attach_count > 1:
            attach_count = 0
    return root


def draw(node, prefix=""):
    if node is None:
        return []
    lines = [prefix + str(node.key)]
    for child in (node.left, node.right):
        if child is not None:
            lines += draw(child, prefix + "  ")
    return lines


def main():
    hot = int(sys.argv[1]) if len(sys.argv) > 1 else 2048
    # Hot keys 1..hot share one source; cold keys hot+1..2*hot are unrelated links; they alternate.
    keys = [k for i in range(1, hot + 1) for k in (i, hot + i)]
    for name, threshold in (("0.7.3 (threshold)", True), ("Chen", False)):
        root = build(keys, threshold)
        print(
            f"{name:17} {size(root)} nodes: height {height(root):4}, "
            f"hot subtree height {height(root.left):4}, bound {maximum_height(size(root))}"
        )
    small = [k for i in range(1, 5) for k in (i, 4 + i)]
    print(f"\nkeys {small}")
    for name, threshold in (("0.7.3 (threshold)", True), ("Chen", False)):
        print(f"{name}:")
        print("\n".join(draw(build(small, threshold), "  ")))


if __name__ == "__main__":
    main()
