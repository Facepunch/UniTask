#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

using Cysharp.Threading.Tasks.Internal;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Cysharp.Threading.Tasks
{
    public partial struct UniTask
    {
#if UNITY_2018_3_OR_NEWER

        /// <summary>
        /// If running on mainthread, do nothing. Otherwise, same as UniTask.Yield(PlayerLoopTiming.Update).
        /// </summary>
        public static SwitchToMainThreadAwaitable SwitchToMainThread(CancellationToken cancellationToken = default)
        {
            return new SwitchToMainThreadAwaitable(PlayerLoopTiming.Update, cancellationToken);
        }

        /// <summary>
        /// If running on mainthread, do nothing. Otherwise, same as UniTask.Yield(timing).
        /// </summary>
        public static SwitchToMainThreadAwaitable SwitchToMainThread(PlayerLoopTiming timing, CancellationToken cancellationToken = default)
        {
            return new SwitchToMainThreadAwaitable(timing, cancellationToken);
        }

        /// <summary>
        /// Return to mainthread(same as await SwitchToMainThread) after using scope is closed.
        /// </summary>
        public static ReturnToMainThread ReturnToMainThread(CancellationToken cancellationToken = default)
        {
            return new ReturnToMainThread(PlayerLoopTiming.Update, cancellationToken);
        }

        /// <summary>
        /// Return to mainthread(same as await SwitchToMainThread) after using scope is closed.
        /// </summary>
        public static ReturnToMainThread ReturnToMainThread(PlayerLoopTiming timing, CancellationToken cancellationToken = default)
        {
            return new ReturnToMainThread(timing, cancellationToken);
        }

        /// <summary>
        /// Queue the action to PlayerLoop.
        /// </summary>
        public static void Post(Action action, PlayerLoopTiming timing = PlayerLoopTiming.Update)
        {
            PlayerLoopHelper.AddContinuation(timing, action);
        }

#endif

        public static SwitchToThreadPoolAwaitable SwitchToThreadPool()
        {
            return new SwitchToThreadPoolAwaitable();
        }

        /// <summary>
        /// Note: use SwitchToThreadPool is recommended.
        /// </summary>
        public static SwitchToTaskPoolAwaitable SwitchToTaskPool()
        {
            return new SwitchToTaskPoolAwaitable();
        }

        public static SwitchToSynchronizationContextAwaitable SwitchToSynchronizationContext(SynchronizationContext synchronizationContext, CancellationToken cancellationToken = default)
        {
            Error.ThrowArgumentNullException(synchronizationContext, nameof(synchronizationContext));
            return new SwitchToSynchronizationContextAwaitable(synchronizationContext, cancellationToken);
        }

        public static ReturnToSynchronizationContext ReturnToSynchronizationContext(SynchronizationContext synchronizationContext, CancellationToken cancellationToken = default)
        {
            return new ReturnToSynchronizationContext(synchronizationContext, false, cancellationToken);
        }

        public static ReturnToSynchronizationContext ReturnToCurrentSynchronizationContext(bool dontPostWhenSameContext = true, CancellationToken cancellationToken = default)
        {
            return new ReturnToSynchronizationContext(SynchronizationContext.Current, dontPostWhenSameContext, cancellationToken);
        }
    }

#if UNITY_2018_3_OR_NEWER

    public struct SwitchToMainThreadAwaitable
    {
        readonly PlayerLoopTiming playerLoopTiming;
        readonly CancellationToken cancellationToken;

        public SwitchToMainThreadAwaitable(PlayerLoopTiming playerLoopTiming, CancellationToken cancellationToken)
        {
            this.playerLoopTiming = playerLoopTiming;
            this.cancellationToken = cancellationToken;
        }

        public Awaiter GetAwaiter() => new Awaiter(playerLoopTiming, cancellationToken);

        public struct Awaiter : ICriticalNotifyCompletion
        {
            readonly PlayerLoopTiming playerLoopTiming;
            readonly CancellationToken cancellationToken;

            public Awaiter(PlayerLoopTiming playerLoopTiming, CancellationToken cancellationToken)
            {
                this.playerLoopTiming = playerLoopTiming;
                this.cancellationToken = cancellationToken;
            }

            public bool IsCompleted
            {
                get
                {
                    var currentThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
                    if (PlayerLoopHelper.MainThreadId == currentThreadId)
                    {
                        return true; // run immediate.
                    }
                    else
                    {
                        return false; // register continuation.
                    }
                }
            }

            public void GetResult() { cancellationToken.ThrowIfCancellationRequested(); }

            public void OnCompleted(Action continuation)
            {
                PlayerLoopHelper.AddContinuation(playerLoopTiming, continuation);
            }

            public void UnsafeOnCompleted(Action continuation)
            {
                PlayerLoopHelper.AddContinuation(playerLoopTiming, continuation);
            }
        }
    }

    public struct ReturnToMainThread
    {
        readonly PlayerLoopTiming playerLoopTiming;
        readonly CancellationToken cancellationToken;

        public ReturnToMainThread(PlayerLoopTiming playerLoopTiming, CancellationToken cancellationToken)
        {
            this.playerLoopTiming = playerLoopTiming;
            this.cancellationToken = cancellationToken;
        }

        public Awaiter DisposeAsync()
        {
            return new Awaiter(playerLoopTiming, cancellationToken); // run immediate.
        }

        public readonly struct Awaiter : ICriticalNotifyCompletion
        {
            readonly PlayerLoopTiming timing;
            readonly CancellationToken cancellationToken;

            public Awaiter(PlayerLoopTiming timing, CancellationToken cancellationToken)
            {
                this.timing = timing;
                this.cancellationToken = cancellationToken;
            }

            public Awaiter GetAwaiter() => this;

            public bool IsCompleted => PlayerLoopHelper.MainThreadId == System.Threading.Thread.CurrentThread.ManagedThreadId;

            public void GetResult() { cancellationToken.ThrowIfCancellationRequested(); }

            public void OnCompleted(Action continuation)
            {
                PlayerLoopHelper.AddContinuation(timing, continuation);
            }

            public void UnsafeOnCompleted(Action continuation)
            {
                PlayerLoopHelper.AddContinuation(timing, continuation);
            }
        }
    }

#endif

    public struct SwitchToThreadPoolAwaitable
    {
        public Awaiter GetAwaiter() => new Awaiter();

        public struct Awaiter : ICriticalNotifyCompletion
        {
            static readonly WaitCallback switchToCallback = Callback;

            class PooledRunner
            {
                public Action Continuation;
                public object PoolWorkItem;
            };

            static TaskPool<PooledRunner> pooledRunners = new();
            static bool usePoolRunners;

            public bool IsCompleted => false;
            public void GetResult() { }

            public void OnCompleted(Action continuation)
            {
                if (usePoolRunners)
                {
                    EnqueueTask(continuation);
                }
                else
                {
                    ThreadPool.QueueUserWorkItem(switchToCallback, continuation);
                }
            }

            public void UnsafeOnCompleted(Action continuation)
            {
#if NETCOREAPP3_1
                ThreadPool.UnsafeQueueUserWorkItem(ThreadPoolWorkItem.Create(continuation), false);
#else
                if (usePoolRunners)
                {
                    EnqueueTask(continuation);
                }
                else
                {
                    ThreadPool.UnsafeQueueUserWorkItem(switchToCallback, continuation);
                }
#endif
            }

            static void Callback(object state)
            {
                var continuation = (Action)state;
                continuation();
            }

            [ThreadStatic]
            static object[] workItemParams;
            static Func<object> createWorkItem;
            static Action<object, object, object> updateWorkItem;

            [ThreadStatic]
            static object[] enqueueParams;
            static Action<object> enqueueWorkItem;

            public static void SetPoolRunnersActive(bool newState)
            {
                if (newState == usePoolRunners)
                {
                    return;
                }

                if (newState)
                {
                    Assembly mscorlibAssembly = Assembly.GetAssembly(typeof(ThreadPool));
                    Module[] modules = mscorlibAssembly.GetModules();
                    Type poolGlobalsType = null;
                    Type threadPoolWorkQueueType = null;
                    Type workItemCBType = null;
                    Type stackMarkType = null;
                    foreach (Module module in modules) // unlikely more than 1, but playing it safe
                    {
                        poolGlobalsType ??= module.GetType("System.Threading.ThreadPoolGlobals");
                        threadPoolWorkQueueType ??= module.GetType("System.Threading.ThreadPoolWorkQueue");
                        workItemCBType ??= module.GetType("System.Threading.QueueUserWorkItemCallback");
                        stackMarkType ??= module.GetType("System.Threading.StackCrawlMark");
                    }

                    // using lambdas to reduce amount of manually captured/cached state
                    createWorkItem = () =>
                    {
                        if (workItemParams == null)
                        {
                            workItemParams = new object[]
                            { // QueueUserWorkItemCallback ctor params
                                /* callback */ null, 
                                /* stateObj */ null, 
                                /* isCompressed */ false, 
                                /* stackMark */ null
                            };
                        }

                        object stackMark = Activator.CreateInstance(stackMarkType); // value type
                        workItemParams[3] = stackMark;
                        BindingFlags ctorFlags = BindingFlags.DeclaredOnly | BindingFlags.NonPublic
                            | BindingFlags.Instance | BindingFlags.CreateInstance;
                        return Activator.CreateInstance(workItemCBType, ctorFlags,
                            null, workItemParams, null);
                    };

                    BindingFlags privateFieldFlags = BindingFlags.DeclaredOnly | BindingFlags.Instance
                        | BindingFlags.NonPublic;
                    FieldInfo callbackField = workItemCBType.GetMember("callback", privateFieldFlags)[0] as FieldInfo;
                    FieldInfo stateField = workItemCBType.GetMember("state", privateFieldFlags)[0] as FieldInfo;

                    updateWorkItem = (object workItem, object callback, object state) =>
                    {
                        callbackField.SetValue(workItem, callback);
                        stateField.SetValue(workItem, state);
                    };

                    BindingFlags staticFieldFlags = BindingFlags.DeclaredOnly | BindingFlags.Static
                        | BindingFlags.Public;
                    FieldInfo workQueueField = poolGlobalsType.GetMember("workQueue", staticFieldFlags)[0]
                        as FieldInfo;
                    object globalWorkQueue = workQueueField.GetValue(null);

                    BindingFlags publicFieldFlags = BindingFlags.DeclaredOnly | BindingFlags.Instance
                            | BindingFlags.Public;
                    MethodInfo enqueueMethod = threadPoolWorkQueueType.GetMember("Enqueue", publicFieldFlags)[0]
                            as MethodInfo;

                    enqueueWorkItem = (object callback) =>
                    {
                        if (enqueueParams == null)
                        {
                            enqueueParams = new object[]
                            { // ThreadPoolWorkQueue.Enqueue params
                                /* callback */ null,
                                /* forceGlobal: */ true
                            };
                        }

                        enqueueParams[0] = callback;
                        // TODO: we use isDefault as false, which prevents context from flowing
                        // This could be a problem for OnContinue (as it tries to flow context downstream)
                        enqueueMethod.Invoke(globalWorkQueue, enqueueParams);
                    };
                }

                usePoolRunners = newState;
            }

            public static void DisablePoolRunners() => usePoolRunners = false;

            static readonly WaitCallback switchToPooledRunner = PooledRunnerCallback;

            static void EnqueueTask(Action continuation)
            {
                if (!pooledRunners.TryPop(out PooledRunner runner))
                {
                    runner = new();
                    runner.PoolWorkItem = createWorkItem();
                }
                updateWorkItem(runner.PoolWorkItem, switchToPooledRunner, runner);
                runner.Continuation = continuation;
                enqueueWorkItem(runner.PoolWorkItem);
            }

            static void PooledRunnerCallback(object state)
            {
                PooledRunner runner = (PooledRunner)state;
                runner.Continuation();
                pooledRunners.TryPush(runner);
            }
        }

#if NETCOREAPP3_1

        sealed class ThreadPoolWorkItem : IThreadPoolWorkItem
        {
            static TaskPool<ThreadPoolWorkItem> pool = new();

            static ThreadPoolWorkItem()
            {
                TaskPool.RegisterSizeGetter(typeof(ThreadPoolWorkItem), () => pool.Size);
            }

            Action continuation;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static ThreadPoolWorkItem Create(Action continuation)
            {
                if (!pool.TryPop(out var item))
                {
                    item = new ThreadPoolWorkItem();
                }

                item.continuation = continuation;
                return item;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Execute()
            {
                var call = continuation;
                continuation = null;
                if (call != null)
                {
                    pool.TryPush(this);
                    call.Invoke();
                }
            }
        }

#endif
    }

    public struct SwitchToTaskPoolAwaitable
    {
        public Awaiter GetAwaiter() => new Awaiter();

        public struct Awaiter : ICriticalNotifyCompletion
        {
            static readonly Action<object> switchToCallback = Callback;

            public bool IsCompleted => false;
            public void GetResult() { }

            public void OnCompleted(Action continuation)
            {
                Task.Factory.StartNew(switchToCallback, continuation, CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
            }

            public void UnsafeOnCompleted(Action continuation)
            {
                Task.Factory.StartNew(switchToCallback, continuation, CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
            }

            static void Callback(object state)
            {
                var continuation = (Action)state;
                continuation();
            }
        }
    }

    public struct SwitchToSynchronizationContextAwaitable
    {
        readonly SynchronizationContext synchronizationContext;
        readonly CancellationToken cancellationToken;

        public SwitchToSynchronizationContextAwaitable(SynchronizationContext synchronizationContext, CancellationToken cancellationToken)
        {
            this.synchronizationContext = synchronizationContext;
            this.cancellationToken = cancellationToken;
        }

        public Awaiter GetAwaiter() => new Awaiter(synchronizationContext, cancellationToken);

        public struct Awaiter : ICriticalNotifyCompletion
        {
            static readonly SendOrPostCallback switchToCallback = Callback;
            readonly SynchronizationContext synchronizationContext;
            readonly CancellationToken cancellationToken;

            public Awaiter(SynchronizationContext synchronizationContext, CancellationToken cancellationToken)
            {
                this.synchronizationContext = synchronizationContext;
                this.cancellationToken = cancellationToken;
            }

            public bool IsCompleted => false;
            public void GetResult() { cancellationToken.ThrowIfCancellationRequested(); }

            public void OnCompleted(Action continuation)
            {
                synchronizationContext.Post(switchToCallback, continuation);
            }

            public void UnsafeOnCompleted(Action continuation)
            {
                synchronizationContext.Post(switchToCallback, continuation);
            }

            static void Callback(object state)
            {
                var continuation = (Action)state;
                continuation();
            }
        }
    }

    public struct ReturnToSynchronizationContext
    {
        readonly SynchronizationContext syncContext;
        readonly bool dontPostWhenSameContext;
        readonly CancellationToken cancellationToken;

        public ReturnToSynchronizationContext(SynchronizationContext syncContext, bool dontPostWhenSameContext, CancellationToken cancellationToken)
        {
            this.syncContext = syncContext;
            this.dontPostWhenSameContext = dontPostWhenSameContext;
            this.cancellationToken = cancellationToken;
        }

        public Awaiter DisposeAsync()
        {
            return new Awaiter(syncContext, dontPostWhenSameContext, cancellationToken);
        }

        public struct Awaiter : ICriticalNotifyCompletion
        {
            static readonly SendOrPostCallback switchToCallback = Callback;

            readonly SynchronizationContext synchronizationContext;
            readonly bool dontPostWhenSameContext;
            readonly CancellationToken cancellationToken;

            public Awaiter(SynchronizationContext synchronizationContext, bool dontPostWhenSameContext, CancellationToken cancellationToken)
            {
                this.synchronizationContext = synchronizationContext;
                this.dontPostWhenSameContext = dontPostWhenSameContext;
                this.cancellationToken = cancellationToken;
            }

            public Awaiter GetAwaiter() => this;

            public bool IsCompleted
            {
                get
                {
                    if (!dontPostWhenSameContext) return false;

                    var current = SynchronizationContext.Current;
                    if (current == synchronizationContext)
                    {
                        return true;
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            public void GetResult() { cancellationToken.ThrowIfCancellationRequested(); }

            public void OnCompleted(Action continuation)
            {
                synchronizationContext.Post(switchToCallback, continuation);
            }

            public void UnsafeOnCompleted(Action continuation)
            {
                synchronizationContext.Post(switchToCallback, continuation);
            }

            static void Callback(object state)
            {
                var continuation = (Action)state;
                continuation();
            }
        }
    }
}
