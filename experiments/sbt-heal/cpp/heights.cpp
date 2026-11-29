// Measures the height of the Collections.Methods C++ trees for the workloads of issue #577.
// Build against old or new headers by changing the include path of Platform.Collections.Methods, see README.md.
#include <gtest/gtest.h>
#include <Platform.Collections.Methods.h>
#include "Trees.h"
#include <cstdio>

using namespace Platform::Collections::Methods::Tests;

constexpr std::uint32_t N = 4096;
constexpr std::size_t Capacity = (2 * N) + 2;

template <typename TTree> int Height(TTree& tree, std::uint32_t node)
{
    return node == 0 ? 0 : 1 + std::max(Height(tree, tree.LeftOf(node)), Height(tree, tree.RightOf(node)));
}

template <typename TTree> void Measure(const char* name)
{
    auto interleaved = std::make_unique<TTree>();
    for (std::uint32_t i = 1; i <= N; i++)
    {
        interleaved->Attach(&interleaved->Root, i);
        interleaved->Attach(&interleaved->Root, N + i);
    }
    auto detached = std::make_unique<TTree>();
    for (std::uint32_t i = 1; i <= N; i++)
    {
        detached->Attach(&detached->Root, i);
    }
    for (std::uint32_t i = 1; i <= N - 64; i++)
    {
        detached->Detach(&detached->Root, i);
    }
    // Detach everything except the path from the root to key 1: without Maintain on detach, that path stays as it is.
    auto path = std::make_unique<TTree>();
    for (std::uint32_t i = 1; i <= N; i++)
    {
        path->Attach(&path->Root, i);
    }
    std::unordered_set<std::uint32_t> keep;
    for (auto node = path->Root; node != 0; node = path->LeftOf(node))
    {
        keep.insert(node);
    }
    for (std::uint32_t i = 1; i <= N; i++)
    {
        if (!keep.contains(i))
        {
            path->Detach(&path->Root, i);
        }
    }
    std::printf("%-32s keep the path to key 1: %u nodes, height %d\n", name, path->Count(), Height(*path, path->Root));
    std::printf("%-32s interleaved %u nodes: height %d; after detaching %u of %u: %u nodes, height %d\n",
        name, interleaved->Count(), Height(*interleaved, interleaved->Root), N - 64, N, detached->Count(), Height(*detached, detached->Root));
}

int main()
{
    Measure<SizeBalancedTree<Capacity, std::uint32_t>>("SizeBalancedTree");
    Measure<RecursionlessSizeBalancedTree<Capacity, std::uint32_t>>("RecursionlessSizeBalancedTree");
    Measure<SizedAndThreadedAVLBalancedTree<Capacity, std::uint32_t>>("SizedAndThreadedAVLBalancedTree");
    return 0;
}
