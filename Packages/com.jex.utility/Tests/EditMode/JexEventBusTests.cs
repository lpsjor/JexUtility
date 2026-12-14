using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jex.Utility.Messaging;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jex.Utility.Tests
{
    public sealed class JexEventBusTests
    {
        private JexEventBus _bus;

        private readonly struct SampleSyncEvent : IJexSyncEvent
        {
            public readonly int Value;

            public SampleSyncEvent(int value)
            {
                Value = value;
            }
        }

        private readonly struct SampleAsyncEvent : IJexAsyncEvent
        {
            public readonly int Value;

            public SampleAsyncEvent(int value)
            {
                Value = value;
            }
        }

        private readonly struct DualEvent : IJexSyncEvent, IJexAsyncEvent
        {
            public readonly int Value;

            public DualEvent(int value)
            {
                Value = value;
            }
        }

        [SetUp]
        public void SetUp()
        {
            _bus = new JexEventBus();
        }

        [TearDown]
        public void TearDown()
        {
            _bus.Dispose();
            JexEventBus.Global.Clear();
        }

        [Test]
        public void SyncSubscribeIsolatesExceptionsAndRemovesLastDuplicate()
        {
            var received = new List<string>();
            Action<SampleSyncEvent> first = evt => received.Add($"A:{evt.Value}");
            Action<SampleSyncEvent> second = evt => received.Add($"B:{evt.Value}");

            _bus.Subscribe(first);
            _bus.Subscribe<SampleSyncEvent>(_ => throw new InvalidOperationException("boom"));
            _bus.Subscribe(first);
            _bus.Subscribe(second);

            LogAssert.Expect(LogType.Exception, "InvalidOperationException: boom");
            _bus.Publish(new SampleSyncEvent(1));
            Assert.That(received, Is.EqualTo(new[] { "A:1", "A:1", "B:1" }));

            received.Clear();
            _bus.Unsubscribe(first);

            LogAssert.Expect(LogType.Exception, "InvalidOperationException: boom");
            _bus.Publish(new SampleSyncEvent(2));
            Assert.That(received, Is.EqualTo(new[] { "A:2", "B:2" }));
        }

        [Test]
        public void SyncDispatchUsesStableSnapshotAcrossReEntrantMutationsAndClear()
        {
            var received = new List<string>();
            Action<SampleSyncEvent> removed = null;
            Action<SampleSyncEvent> late = evt => received.Add($"late:{evt.Value}");
            removed = evt => received.Add($"removed:{evt.Value}");

            _bus.Subscribe<SampleSyncEvent>(evt =>
            {
                received.Add($"first:{evt.Value}");
                _bus.Subscribe(late);
                _bus.Unsubscribe(removed);
            });
            _bus.Subscribe(removed);

            _bus.Publish(new SampleSyncEvent(1));
            Assert.That(received, Is.EqualTo(new[] { "first:1" }));

            received.Clear();
            _bus.Publish(new SampleSyncEvent(2));
            Assert.That(received, Is.EqualTo(new[] { "first:2", "late:2" }));

            received.Clear();
            _bus.Clear();
            _bus.Publish(new SampleSyncEvent(3));
            Assert.That(received, Is.Empty);

            _bus.Subscribe(late);
            _bus.Publish(new SampleSyncEvent(4));
            Assert.That(received, Is.EqualTo(new[] { "late:4" }));
        }

        [UnityTest]
        public IEnumerator DualInterfaceEventKeepsSyncAndAsyncChannelsIsolated() =>
            TaskTestExtensions.Run(async () =>
            {
                var calls = new List<string>();
                _bus.Subscribe<DualEvent>(evt => calls.Add($"sync:{evt.Value}"));
                _bus.SubscribeAsync<DualEvent>((evt, _) =>
                {
                    calls.Add($"async:{evt.Value}");
                    return Task.CompletedTask;
                });

                _bus.Publish(new DualEvent(1));
                Assert.That(calls, Is.EqualTo(new[] { "sync:1" }));

                calls.Clear();
                await _bus.PublishAsync(new DualEvent(2));
                Assert.That(calls, Is.EqualTo(new[] { "async:2" }));
            });

        [UnityTest]
        public IEnumerator PublishAsyncSnapshotsSubscribersBeforeDispatch() =>
            TaskTestExtensions.Run(async () =>
            {
                var calls = new List<string>();
                Func<SampleAsyncEvent, CancellationToken, Task> lateAsync = (evt, _) =>
                {
                    calls.Add($"late:{evt.Value}");
                    return Task.CompletedTask;
                };

                _bus.SubscribeAsync<SampleAsyncEvent>((evt, _) =>
                {
                    calls.Add($"first:{evt.Value}");
                    _bus.SubscribeAsync(lateAsync);
                    return Task.CompletedTask;
                });
                _bus.SubscribeAsync<SampleAsyncEvent>(async (evt, _) =>
                {
                    await Awaitable.NextFrameAsync();
                    calls.Add($"second:{evt.Value}");
                });

                await _bus.PublishAsync(new SampleAsyncEvent(1));
                Assert.That(calls, Is.EqualTo(new[] { "first:1", "second:1" }));

                calls.Clear();
                await _bus.PublishAsync(new SampleAsyncEvent(2));
                Assert.That(calls.Count, Is.EqualTo(3));
                Assert.That(calls[0], Is.EqualTo("first:2"));
                Assert.That(calls.GetRange(1, 2), Is.EquivalentTo(new[] { "second:2", "late:2" }));
            });

        [UnityTest]
        public IEnumerator PublishAsyncRespectsPreCancelledToken() =>
            TaskTestExtensions.Run(async () =>
            {
                var invoked = false;
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) =>
                {
                    invoked = true;
                    return Task.CompletedTask;
                });

                using var preCancelled = new CancellationTokenSource();
                preCancelled.Cancel();
                var threwPreCancelled = false;
                try
                {
                    await _bus.PublishAsync(new SampleAsyncEvent(1), preCancelled.Token);
                }
                catch (OperationCanceledException)
                {
                    threwPreCancelled = true;
                }

                Assert.That(threwPreCancelled, Is.True);
                Assert.That(invoked, Is.False);
            });

        [UnityTest]
        public IEnumerator PublishAsyncPropagatesSyncHandlerCancellationSingleAndMulti() =>
            TaskTestExtensions.Run(async () =>
            {
                using var singleCts = new CancellationTokenSource();
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) =>
                {
                    singleCts.Cancel();
                    singleCts.Token.ThrowIfCancellationRequested();
                    return Task.CompletedTask;
                });

                var singleThrew = false;
                try
                {
                    await _bus.PublishAsync(new SampleAsyncEvent(1), singleCts.Token);
                }
                catch (OperationCanceledException)
                {
                    singleThrew = true;
                }

                Assert.That(singleThrew, Is.True);

                _bus.Clear();
                using var multiCts = new CancellationTokenSource();
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) =>
                {
                    multiCts.Cancel();
                    multiCts.Token.ThrowIfCancellationRequested();
                    return Task.CompletedTask;
                });
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) => Task.CompletedTask);

                var multiThrew = false;
                try
                {
                    await _bus.PublishAsync(new SampleAsyncEvent(2), multiCts.Token);
                }
                catch (OperationCanceledException)
                {
                    multiThrew = true;
                }

                Assert.That(multiThrew, Is.True);
            });

        [UnityTest]
        public IEnumerator DetachedSlowSubscriberCancellationProducesZeroUnobservedExceptions() =>
            TaskTestExtensions.Run(async () =>
            {
                var unobserved = new List<Exception>();
                EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, args) =>
                {
                    unobserved.Add(args.Exception);
                    args.SetObserved();
                };
                TaskScheduler.UnobservedTaskException += handler;

                try
                {
                    var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var releaseSecond = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var publishCts = new CancellationTokenSource();

                    _bus.SubscribeAsync<SampleAsyncEvent>(async (_, ct) =>
                    {
                        await releaseFirst.Task;
                        throw new OperationCanceledException(ct);
                    });
                    _bus.SubscribeAsync<SampleAsyncEvent>(async (_, _) =>
                    {
                        await releaseSecond.Task;
                        throw new InvalidOperationException("detached boom");
                    });

                    var publishTask = _bus.PublishAsync(new SampleAsyncEvent(7), publishCts.Token);
                    publishCts.Cancel();

                    var threw = false;
                    try
                    {
                        await publishTask;
                    }
                    catch (OperationCanceledException)
                    {
                        threw = true;
                    }

                    Assert.That(threw, Is.True);

                    LogAssert.Expect(LogType.Exception, "InvalidOperationException: detached boom");
                    releaseFirst.TrySetResult(true);
                    releaseSecond.TrySetResult(true);
                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();

                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    Assert.That(unobserved, Is.Empty);
                }
                finally
                {
                    TaskScheduler.UnobservedTaskException -= handler;
                }
            });

        [UnityTest]
        public IEnumerator PublishAsyncIsolatesSyncFaultedPendingExceptionsAndNullTasks() =>
            TaskTestExtensions.Run(async () =>
            {
                var received = new List<int>();
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) => null);
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) => throw new InvalidOperationException("sync boom"));
                _bus.SubscribeAsync<SampleAsyncEvent>((_, _) =>
                    Task.FromException(new InvalidOperationException("faulted boom")));
                _bus.SubscribeAsync<SampleAsyncEvent>(async (_, _) =>
                {
                    await Awaitable.NextFrameAsync();
                    throw new InvalidOperationException("pending boom");
                });
                _bus.SubscribeAsync<SampleAsyncEvent>((evt, _) =>
                {
                    received.Add(evt.Value);
                    return Task.CompletedTask;
                });

                LogAssert.Expect(LogType.Exception, "InvalidOperationException: sync boom");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: faulted boom");
                LogAssert.Expect(LogType.Exception, "InvalidOperationException: pending boom");

                await _bus.PublishAsync(new SampleAsyncEvent(42));
                Assert.That(received, Is.EqualTo(new[] { 42 }));
            });

        [Test]
        public void SyncNestedReentrantPublishAndResizeWithUnsubscribeSkipsRemovedAndCompacts()
        {
            var received = new List<string>();
            Action<SampleSyncEvent> h2 = evt => received.Add($"h2:{evt.Value}");
            Action<SampleSyncEvent> h4 = evt => received.Add($"h4:{evt.Value}");

            _bus.Subscribe<SampleSyncEvent>(evt =>
            {
                received.Add($"h0:{evt.Value}");
                if (evt.Value == 1)
                {
                    _bus.Subscribe(h4);
                    _bus.Unsubscribe(h2);
                    _bus.Publish(new SampleSyncEvent(99));
                }
            });
            _bus.Subscribe<SampleSyncEvent>(evt => received.Add($"h1:{evt.Value}"));
            _bus.Subscribe(h2);
            _bus.Subscribe<SampleSyncEvent>(evt => received.Add($"h3:{evt.Value}"));

            _bus.Publish(new SampleSyncEvent(1));
            Assert.That(received, Is.EqualTo(new[]
            {
                "h0:1", "h0:99", "h1:99", "h3:99", "h4:99", "h1:1", "h3:1"
            }));

            received.Clear();
            _bus.Publish(new SampleSyncEvent(2));
            Assert.That(received, Is.EqualTo(new[]
            {
                "h0:2", "h1:2", "h3:2", "h4:2"
            }));
        }

        [Test]
        public void SyncClearDuringPublishStopsRemainingHandlersAndAllowsFreshSubscribe()
        {
            var received = new List<string>();
            Action<SampleSyncEvent> fresh = evt => received.Add($"fresh:{evt.Value}");

            _bus.Subscribe<SampleSyncEvent>(evt =>
            {
                received.Add($"first:{evt.Value}");
                _bus.Clear();
                _bus.Subscribe(fresh);
            });
            _bus.Subscribe<SampleSyncEvent>(evt => received.Add($"second:{evt.Value}"));

            _bus.Publish(new SampleSyncEvent(1));
            Assert.That(received, Is.EqualTo(new[] { "first:1" }));

            received.Clear();
            _bus.Publish(new SampleSyncEvent(2));
            Assert.That(received, Is.EqualTo(new[] { "fresh:2" }));
        }

        [UnityTest]
        public IEnumerator UnsubscribeHandlesFirstOnlyMissingAndAsyncBoundaries() =>
            TaskTestExtensions.Run(async () =>
            {
                var syncCalls = new List<string>();
                Action<SampleSyncEvent> first = evt => syncCalls.Add($"first:{evt.Value}");
                Action<SampleSyncEvent> second = evt => syncCalls.Add($"second:{evt.Value}");
                Action<SampleSyncEvent> missing = evt => syncCalls.Add($"missing:{evt.Value}");

                _bus.Unsubscribe(missing);
                _bus.Subscribe(first);
                _bus.Subscribe(second);
                _bus.Unsubscribe(missing);
                _bus.Unsubscribe(first);

                _bus.Publish(new SampleSyncEvent(1));
                Assert.That(syncCalls, Is.EqualTo(new[] { "second:1" }));

                syncCalls.Clear();
                _bus.Unsubscribe(second);
                _bus.Publish(new SampleSyncEvent(2));
                Assert.That(syncCalls, Is.Empty);

                _bus.Subscribe(first);
                _bus.Publish(new SampleSyncEvent(3));
                Assert.That(syncCalls, Is.EqualTo(new[] { "first:3" }));

                var asyncCalls = new List<int>();
                Func<SampleAsyncEvent, CancellationToken, Task> asyncHandler = (evt, _) =>
                {
                    asyncCalls.Add(evt.Value);
                    return Task.CompletedTask;
                };

                _bus.SubscribeAsync(asyncHandler);
                _bus.UnsubscribeAsync(asyncHandler);
                await _bus.PublishAsync(new SampleAsyncEvent(10));
                Assert.That(asyncCalls, Is.Empty);
            });
    }
}