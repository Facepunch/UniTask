#pragma warning disable CS1998 

using Cysharp.Threading.Tasks;
using Cysharp.Threading.Tasks.Linq;
using FluentAssertions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Xunit;

namespace NetCoreTests
{
    public class UniTaskPoolTests
    {
        [Fact]
        public async Task No_Object_Should_Be_Checked_Out_Twice()
        {
            TaskPool<Node> pool = new();

            const int nodeCount = 6400;

            Node[] nodes = Enumerable.Range(0, nodeCount)
                .Select(x => new Node { Id = x })
                .ToArray();

            foreach (Node n in nodes)
            {
                pool.TryPush(n);
            }

            ConcurrentDictionary<int, int> active = new();

            int totalLoop = 0;
            int totalDupes = 0;

            const int loops = 1_000_000;

            List<Task> tasks = Enumerable.Range(0, Environment.ProcessorCount * 4).Select(x => Task.Run(() =>
            {
                for (int i = 0; i < 1_000_000; i++)
                {
                    Interlocked.Increment(ref totalLoop);
                    if (!pool.TryPop(out Node node))
                    {
                        continue;
                    }

                    if (!active.TryAdd(node.Id, 0))
                    {
                        Interlocked.Increment(ref totalDupes);
                    }

                    Thread.Yield();

                    active.TryRemove(node.Id, out _);
                    pool.TryPush(node);
                }
            })).ToList();

            await Task.WhenAll(tasks);

            Assert.Equal(Environment.ProcessorCount * 4 * loops, totalLoop);
            Assert.Equal(0, totalDupes);
        }

        public sealed class Node
        {
            public int Id;
        }
    }

}
