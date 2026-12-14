using System;
using System.Threading;
using System.Threading.Tasks;
using Jex.Utility.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jex.Utility.Messaging
{
    public interface IJexEvent
    {
    }

    public interface IJexSyncEvent : IJexEvent
    {
    }

    public interface IJexAsyncEvent : IJexEvent
    {
    }

    public sealed class JexEventBus : IDisposable
    {
        private Channel[] _channels = Array.Empty<Channel>();

        public static JexEventBus Global { get; private set; } = new();

        public void Dispose()
        {
            Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            Global = new JexEventBus();
        }

        public void Clear()
        {
            for (var i = 0; i < _channels.Length; i++)
            {
                var channel = _channels[i];
                if (channel == null) continue;
                channel.Clear();
                _channels[i] = null;
            }
        }

        public void Subscribe<T>(Action<T> handler) where T : struct, IJexSyncEvent
        {
            if (handler == null) return;
            GetOrAddChannel<Action<T>>().Add(handler);
        }

        public void SubscribeAsync<T>(Func<T, CancellationToken, Task> handler) where T : struct, IJexAsyncEvent
        {
            if (handler == null) return;
            GetOrAddChannel<Func<T, CancellationToken, Task>>().Add(handler);
        }

        public void Unsubscribe<T>(Action<T> handler) where T : struct, IJexSyncEvent
        {
            if (handler == null) return;
            FindChannel<Action<T>>()?.Remove(handler);
        }

        public void UnsubscribeAsync<T>(Func<T, CancellationToken, Task> handler) where T : struct, IJexAsyncEvent
        {
            if (handler == null) return;
            FindChannel<Func<T, CancellationToken, Task>>()?.Remove(handler);
        }

        public void Publish<T>(T eventData) where T : struct, IJexSyncEvent
        {
            var channel = FindChannel<Action<T>>();
            if (channel == null || channel.Count == 0) return;
            Invoke(channel, eventData);
        }

        public Task PublishAsync<T>(T eventData, CancellationToken cancellationToken = default)
            where T : struct, IJexAsyncEvent
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled(cancellationToken);

            var channel = FindChannel<Func<T, CancellationToken, Task>>();
            if (channel == null || channel.Count == 0) return Task.CompletedTask;
            return InvokeAsync(channel, eventData, cancellationToken);
        }

        private Channel<TDelegate> GetOrAddChannel<TDelegate>() where TDelegate : Delegate
        {
            var id = SlotId.Of<TDelegate>.Value;
            if (id >= _channels.Length)
            {
                var nextSize = _channels.Length == 0 ? 4 : _channels.Length * 2;
                while (nextSize <= id) nextSize *= 2;
                Array.Resize(ref _channels, nextSize);
            }

            var channel = (Channel<TDelegate>)_channels[id];
            if (channel == null)
            {
                channel = new Channel<TDelegate>();
                _channels[id] = channel;
            }

            return channel;
        }

        private Channel<TDelegate> FindChannel<TDelegate>() where TDelegate : Delegate
        {
            var id = SlotId.Of<TDelegate>.Value;
            return (uint)id < (uint)_channels.Length ? (Channel<TDelegate>)_channels[id] : null;
        }

        private static void Invoke<T>(Channel<Action<T>> channel, T eventData)
        {
            var count = channel.BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    var handler = channel[i];
                    if (handler == null) continue;
#if UNITY_EDITOR
                    if (IsDestroyedUnityTarget(handler, typeof(T).Name)) continue;
#endif
                    try
                    {
                        handler(eventData);
                    }
                    catch (Exception ex)
                    {
                        JexLog.Exception(ex);
                    }
                }
            }
            finally
            {
                channel.EndDispatch();
            }
        }

        private static Task InvokeAsync<T>(
            Channel<Func<T, CancellationToken, Task>> channel,
            T eventData,
            CancellationToken cancellationToken)
        {
            Task firstPending = null;
            Task[] pending = null;
            var pendingCount = 0;

            var count = channel.BeginDispatch();
            try
            {
                for (var i = 0; i < count; i++)
                {
                    var handler = channel[i];
                    if (handler == null) continue;
#if UNITY_EDITOR
                    if (IsDestroyedUnityTarget(handler, typeof(T).Name)) continue;
#endif
                    try
                    {
                        var task = handler(eventData, cancellationToken);
                        if (task == null) continue;

                        if (!task.IsCompleted)
                        {
                            var isolated = Isolate(task);
                            if (pendingCount == 0)
                            {
                                firstPending = isolated;
                                pendingCount = 1;
                            }
                            else
                            {
                                if (pending == null)
                                {
                                    pending = new Task[count];
                                    pending[0] = firstPending;
                                }

                                pending[pendingCount++] = isolated;
                            }
                        }
                        else if (task.Status != TaskStatus.RanToCompletion)
                        {
                            task.GetAwaiter().GetResult();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        JexLog.Exception(ex);
                    }
                }
            }
            finally
            {
                channel.EndDispatch();
            }

            if (pendingCount == 0)
                return cancellationToken.IsCancellationRequested
                    ? Task.FromCanceled(cancellationToken)
                    : Task.CompletedTask;

            Task combined;
            if (pendingCount == 1)
            {
                combined = firstPending;
            }
            else
            {
                if (pendingCount != pending.Length) Array.Resize(ref pending, pendingCount);
                combined = Task.WhenAll(pending);
            }

            return cancellationToken.CanBeCanceled
                ? AwaitWithCancellation(combined, cancellationToken)
                : combined;
        }

        private static async Task Isolate(Task task)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                JexLog.Exception(ex);
            }
        }

        private static async Task AwaitWithCancellation(Task task, CancellationToken cancellationToken)
        {
            var cancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(
                       static state => ((TaskCompletionSource<bool>)state).TrySetResult(true),
                       cancelTcs))
            {
                var completed = await Task.WhenAny(task, cancelTcs.Task);
                if (completed == cancelTcs.Task)
                    cancellationToken.ThrowIfCancellationRequested();
            }

            await task;
            cancellationToken.ThrowIfCancellationRequested();
        }

#if UNITY_EDITOR
        private static bool IsDestroyedUnityTarget(Delegate handler, string eventName)
        {
            if (handler.Target is Object unityObj && unityObj == null)
            {
                JexLog.Warning(
                    "JexEventBus",
                    $"Subscriber '{handler.Method.DeclaringType?.Name}.{handler.Method.Name}' for '{eventName}' targets a destroyed UnityEngine.Object. Did you forget to Unsubscribe?");
                return true;
            }

            return false;
        }
#endif

        private static class SlotId
        {
            private static int _next;

            public static class Of<TDelegate> where TDelegate : Delegate
            {
                public static readonly int Value = Interlocked.Increment(ref _next) - 1;
            }
        }

        private abstract class Channel
        {
            public abstract void Clear();
        }

        private sealed class Channel<TDelegate> : Channel where TDelegate : Delegate
        {
            private int _dispatchDepth;
            private TDelegate[] _handlers = new TDelegate[4];
            private bool _hasRemoved;

            public int Count { get; private set; }

            public TDelegate this[int index] => _handlers[index];

            public void Add(TDelegate handler)
            {
                if (Count == _handlers.Length) Array.Resize(ref _handlers, _handlers.Length * 2);

                _handlers[Count++] = handler;
            }

            public void Remove(TDelegate handler)
            {
                if (Count == 0) return;

                var index = Array.LastIndexOf(_handlers, handler, Count - 1);
                if (index < 0) return;

                if (_dispatchDepth > 0)
                {
                    _handlers[index] = null;
                    _hasRemoved = true;
                    return;
                }

                var tail = Count - index - 1;
                if (tail > 0) Array.Copy(_handlers, index + 1, _handlers, index, tail);
                _handlers[--Count] = null;
            }

            public override void Clear()
            {
                if (Count == 0) return;

                Array.Clear(_handlers, 0, Count);
                if (_dispatchDepth > 0)
                {
                    _hasRemoved = true;
                    return;
                }

                Count = 0;
                _hasRemoved = false;
            }

            public int BeginDispatch()
            {
                _dispatchDepth++;
                return Count;
            }

            public void EndDispatch()
            {
                if (--_dispatchDepth == 0 && _hasRemoved) Compact();
            }

            private void Compact()
            {
                var write = 0;
                for (var read = 0; read < Count; read++)
                {
                    var handler = _handlers[read];
                    if (handler != null) _handlers[write++] = handler;
                }

                if (write < Count) Array.Clear(_handlers, write, Count - write);
                Count = write;
                _hasRemoved = false;
            }
        }
    }
}