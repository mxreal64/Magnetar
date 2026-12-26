namespace Magnetar.RenderGraph;

/// <summary>Builder handle for declaring a pass's read/write resource dependencies.</summary>
public sealed class RGPassBuilder
{
    private readonly RenderGraph.PassNode _node;

    internal RGPassBuilder(RenderGraph.PassNode node)
    {
        _node = node;
    }

    public RGPassBuilder Read(RGTextureHandle texture, RGResourceUsage usage = RGResourceUsage.Sampled)
    {
        _node.Accesses.Add(new RenderGraph.TextureAccess(texture, usage, IsWrite: false));
        return this;
    }

    public RGPassBuilder Write(RGTextureHandle texture, RGResourceUsage usage = RGResourceUsage.ColorAttachment)
    {
        _node.Accesses.Add(new RenderGraph.TextureAccess(texture, usage, IsWrite: true));
        return this;
    }

    public RGPassBuilder MarkSideEffect()
    {
        _node.HasSideEffect = true;
        return this;
    }

    public RGPassBuilder Execute(Action callback)
    {
        _node.ExecuteCallback = callback;
        return this;
    }
}

/// <summary>
/// Declarative frame graph compiler performing:
/// 1. Producer/consumer dependency inference from read/write accesses
/// 2. Dead-pass culling from output/side-effect roots
/// 3. Topological execution ordering
/// 4. Automatic minimal resource barrier insertion
/// 5. Greedy transient render-target memory aliasing
/// </summary>
public sealed class RenderGraph
{
    internal readonly record struct TextureAccess(RGTextureHandle Texture, RGResourceUsage Usage, bool IsWrite);

    internal sealed class TextureNode
    {
        public required int Index { get; init; }
        public required RGTextureDesc Desc { get; init; }
        public required bool IsExternal { get; init; }
        public int LastWriterPass { get; set; } = -1;
    }

    internal sealed class PassNode
    {
        public required int Index { get; init; }
        public required string Name { get; init; }
        public required bool IsAsyncCompute { get; init; }
        public List<TextureAccess> Accesses { get; } = [];
        public HashSet<int> Dependencies { get; } = [];
        public HashSet<int> OrderAfter { get; } = []; // ordering only; never keeps a pass alive
        public bool HasSideEffect { get; set; }
        public Action? ExecuteCallback { get; set; }
    }

    private readonly List<TextureNode> _textures = [];
    private readonly List<PassNode> _passes = [];

    /// <summary>Declares an ephemeral texture owned and aliased by the graph.</summary>
    public RGTextureHandle CreateTransientTexture(RGTextureDesc desc)
    {
        int idx = _textures.Count;
        _textures.Add(new TextureNode { Index = idx, Desc = desc, IsExternal = false });
        return new RGTextureHandle(idx);
    }

    /// <summary>Imports a swapchain or persistent external texture into the graph.</summary>
    public RGTextureHandle ImportExternalTexture(RGTextureDesc desc)
    {
        int idx = _textures.Count;
        _textures.Add(new TextureNode { Index = idx, Desc = desc, IsExternal = true });
        return new RGTextureHandle(idx);
    }

    /// <summary>Registers a graphics or async-compute pass.</summary>
    public RGPassBuilder AddPass(string name, bool isAsyncCompute = false)
    {
        var node = new PassNode
        {
            Index = _passes.Count,
            Name = name,
            IsAsyncCompute = isAsyncCompute
        };
        _passes.Add(node);
        return new RGPassBuilder(node);
    }

    /// <summary>Compiles the declared passes into an ordered, culled, barrier-annotated, aliased execution plan.</summary>
    public RGCompiledPlan Compile()
    {
        // 1. Build dependency edges from write -> read/write ordering (order-independent across registration order).
        var writers = new Dictionary<int, List<int>>();
        foreach (PassNode pass in _passes)
        {
            pass.Dependencies.Clear();
            pass.OrderAfter.Clear();
            foreach (TextureAccess access in pass.Accesses)
            {
                if (!access.IsWrite)
                {
                    continue;
                }

                int tIdx = access.Texture.Index;
                if (!writers.TryGetValue(tIdx, out List<int>? list))
                {
                    list = [];
                    writers[tIdx] = list;
                }

                // Sequential writes to the same texture serialize in declaration order.
                if (list.Count > 0 && list[^1] != pass.Index)
                {
                    pass.Dependencies.Add(list[^1]);
                }

                list.Add(pass.Index);
            }
        }

        foreach (PassNode pass in _passes)
        {
            foreach (TextureAccess access in pass.Accesses)
            {
                if (access.IsWrite)
                {
                    continue;
                }

                if (!writers.TryGetValue(access.Texture.Index, out List<int>? list) || list.Count == 0)
                {
                    continue;
                }

                // Prefer latest writer declared before this pass; otherwise fall back to latest writer registered anywhere.
                int producer = -1;
                for (int w = list.Count - 1; w >= 0; w--)
                {
                    if (list[w] < pass.Index)
                    {
                        producer = list[w];

                        // The next write must not overtake this read.
                        if (w + 1 < list.Count && list[w + 1] != pass.Index)
                        {
                            _passes[list[w + 1]].OrderAfter.Add(pass.Index);
                        }

                        break;
                    }
                }

                if (producer < 0)
                {
                    producer = list[^1];
                }

                if (producer != pass.Index)
                {
                    pass.Dependencies.Add(producer);
                }
            }
        }

        // 2. Dead-pass culling: mark passes reachable from side-effect roots.
        bool[] alive = new bool[_passes.Count];
        var stack = new Stack<int>();
        for (int i = 0; i < _passes.Count; i++)
        {
            if (_passes[i].HasSideEffect)
            {
                alive[i] = true;
                stack.Push(i);
            }
        }

        while (stack.Count > 0)
        {
            int idx = stack.Pop();
            foreach (int dep in _passes[idx].Dependencies)
            {
                if (!alive[dep])
                {
                    alive[dep] = true;
                    stack.Push(dep);
                }
            }
        }

        // 3. Topological sort over alive passes (preserving declaration order when independent).
        var ordered = new List<PassNode>();
        byte[] visited = new byte[_passes.Count];
        for (int i = 0; i < _passes.Count; i++)
        {
            if (alive[i])
            {
                Visit(i, alive, visited, ordered);
            }
        }

        var culled = new List<string>();
        for (int i = 0; i < _passes.Count; i++)
        {
            if (!alive[i])
            {
                culled.Add(_passes[i].Name);
            }
        }

        // 4. Compute automatic minimal barriers + transient resource lifetime intervals.
        var lastUsage = new RGResourceUsage[_textures.Count];
        int[] firstPass = new int[_textures.Count];
        int[] lastPass = new int[_textures.Count];
        Array.Fill(firstPass, -1);
        Array.Fill(lastPass, -1);

        var compiledPasses = new List<RGCompiledPass>(ordered.Count);
        for (int execIdx = 0; execIdx < ordered.Count; execIdx++)
        {
            PassNode pass = ordered[execIdx];
            var barriers = new List<RGTextureBarrier>();

            foreach (TextureAccess access in pass.Accesses)
            {
                int tIdx = access.Texture.Index;
                RGResourceUsage prev = lastUsage[tIdx];
                if (prev != access.Usage || access.IsWrite)
                {
                    barriers.Add(new RGTextureBarrier(
                        access.Texture,
                        _textures[tIdx].Desc.Name,
                        prev,
                        access.Usage));
                    lastUsage[tIdx] = access.Usage;
                }

                if (firstPass[tIdx] < 0) firstPass[tIdx] = execIdx;
                lastPass[tIdx] = execIdx;
            }

            compiledPasses.Add(new RGCompiledPass
            {
                OriginalIndex = pass.Index,
                Name = pass.Name,
                IsAsyncCompute = pass.IsAsyncCompute,
                EntryBarriers = barriers,
                Execute = pass.ExecuteCallback
            });
        }

        // 5. Greedy interval aliasing for transient textures.
        var slotLastPass = new List<int>();
        var slotMaxBytes = new List<ulong>();
        var aliasAssignments = new List<RGAliasSlot>();
        ulong totalUnaliased = 0;

        for (int tIdx = 0; tIdx < _textures.Count; tIdx++)
        {
            TextureNode tex = _textures[tIdx];
            if (tex.IsExternal || firstPass[tIdx] < 0)
            {
                continue;
            }

            ulong bytes = tex.Desc.EstimatedBytes;
            totalUnaliased += bytes;

            int chosenSlot = -1;
            for (int s = 0; s < slotLastPass.Count; s++)
            {
                if (slotLastPass[s] < firstPass[tIdx])
                {
                    chosenSlot = s;
                    slotLastPass[s] = lastPass[tIdx];
                    if (bytes > slotMaxBytes[s]) slotMaxBytes[s] = bytes;
                    break;
                }
            }

            if (chosenSlot < 0)
            {
                chosenSlot = slotLastPass.Count;
                slotLastPass.Add(lastPass[tIdx]);
                slotMaxBytes.Add(bytes);
            }

            aliasAssignments.Add(new RGAliasSlot(
                chosenSlot,
                new RGTextureHandle(tIdx),
                tex.Desc.Name,
                firstPass[tIdx],
                lastPass[tIdx],
                bytes));
        }

        ulong totalAliased = 0;
        foreach (ulong b in slotMaxBytes)
        {
            totalAliased += b;
        }

        return new RGCompiledPlan
        {
            ExecutedPasses = compiledPasses,
            CulledPassNames = culled,
            AliasAssignments = aliasAssignments,
            AliasSlotCount = slotLastPass.Count,
            TotalUnaliasedBytes = totalUnaliased,
            TotalAliasedBytes = totalAliased
        };
    }

    private void Visit(int idx, bool[] alive, byte[] visited, List<PassNode> ordered)
    {
        if (visited[idx] == 2)
        {
            return;
        }

        if (visited[idx] == 1)
        {
            throw new InvalidOperationException($"Render graph has a dependency cycle at pass '{_passes[idx].Name}'.");
        }

        visited[idx] = 1;
        foreach (int dep in _passes[idx].Dependencies.Concat(_passes[idx].OrderAfter))
        {
            if (alive[dep])
            {
                Visit(dep, alive, visited, ordered);
            }
        }

        visited[idx] = 2;
        ordered.Add(_passes[idx]);
    }
}
