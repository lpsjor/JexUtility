using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jex.Utility.Messaging;
using Jex.Utility.Scene;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Jex.Utility.Tests
{
    public sealed class JexSceneManagerTests
    {
        [SetUp]
        public void SetUp()
        {
            JexEventBus.Global.Clear();
            JexSceneManager.ResetForTesting();
        }

        [TearDown]
        public void TearDown()
        {
            JexEventBus.Global.Clear();
            JexSceneManager.ResetForTesting();
        }

        [UnityTest]
        public IEnumerator LoadSceneAsyncRejectsNullAndWhitespaceWithoutPublishingEvents() =>
            TaskTestExtensions.Run(async () =>
            {
                var willLoadCount = 0;
                JexEventBus.Global.SubscribeAsync<JexSceneWillLoadEvent>((_, _) =>
                {
                    willLoadCount++;
                    return Task.CompletedTask;
                });

                Assert.That(await JexSceneManager.LoadSceneAsync(null), Is.False);
                Assert.That(await JexSceneManager.LoadSceneAsync(string.Empty), Is.False);
                Assert.That(await JexSceneManager.LoadSceneAsync("   "), Is.False);
                Assert.That(JexSceneManager.IsLoading, Is.False);
                Assert.That(willLoadCount, Is.EqualTo(0));
            });

        [UnityTest]
        public IEnumerator LoadSceneAsyncRespectsPreCancelledToken() =>
            TaskTestExtensions.Run(async () =>
            {
                var willLoadCount = 0;
                JexEventBus.Global.SubscribeAsync<JexSceneWillLoadEvent>((_, _) =>
                {
                    willLoadCount++;
                    return Task.CompletedTask;
                });

                using var cts = new CancellationTokenSource();
                cts.Cancel();

                var threw = false;
                try
                {
                    await JexSceneManager.LoadSceneAsync("Menu", cancellationToken: cts.Token);
                }
                catch (OperationCanceledException)
                {
                    threw = true;
                }

                Assert.That(threw, Is.True);
                Assert.That(JexSceneManager.IsLoading, Is.False);
                Assert.That(willLoadCount, Is.EqualTo(0));
            });

        [UnityTest]
        public IEnumerator LoadSceneAsyncReleasesLockWhenCancelledDuringWillLoadEvent() =>
            TaskTestExtensions.Run(async () =>
            {
                var receivedScenes = new List<string>();
                using var firstCts = new CancellationTokenSource();
                using var secondCts = new CancellationTokenSource();
                var activeCts = firstCts;

                JexEventBus.Global.SubscribeAsync<JexSceneWillLoadEvent>((evt, _) =>
                {
                    receivedScenes.Add(evt.SceneName);
                    activeCts.Cancel();
                    return Task.CompletedTask;
                });

                var firstThrew = false;
                try
                {
                    await JexSceneManager.LoadSceneAsync("FirstScene", cancellationToken: firstCts.Token);
                }
                catch (OperationCanceledException)
                {
                    firstThrew = true;
                }

                Assert.That(firstThrew, Is.True);
                Assert.That(JexSceneManager.IsLoading, Is.False);

                activeCts = secondCts;
                var secondThrew = false;
                try
                {
                    await JexSceneManager.LoadSceneAsync("SecondScene", cancellationToken: secondCts.Token);
                }
                catch (OperationCanceledException)
                {
                    secondThrew = true;
                }

                Assert.That(secondThrew, Is.True);
                Assert.That(JexSceneManager.IsLoading, Is.False);
                Assert.That(receivedScenes, Is.EqualTo(new[] { "FirstScene", "SecondScene" }));
            });

        [UnityTest]
        public IEnumerator LoadSceneAsyncBlocksReentrantLoadAndUnloadWhileInProgress() =>
            TaskTestExtensions.Run(async () =>
            {
                var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var willLoadCount = 0;
                var willUnloadCount = 0;

                JexEventBus.Global.SubscribeAsync<JexSceneWillLoadEvent>(async (_, ct) =>
                {
                    willLoadCount++;
                    using (ct.Register(() => gate.TrySetCanceled(ct)))
                        await gate.Task;
                });
                JexEventBus.Global.SubscribeAsync<JexSceneWillUnloadEvent>((_, _) =>
                {
                    willUnloadCount++;
                    return Task.CompletedTask;
                });

                using var cts = new CancellationTokenSource();
                var inFlightTask = JexSceneManager.LoadSceneAsync("Primary", isAdditive: true, cancellationToken: cts.Token);

                Assert.That(JexSceneManager.IsLoading, Is.True);
                Assert.That(await JexSceneManager.LoadSceneAsync("Secondary", isAdditive: true), Is.False);
                Assert.That(await JexSceneManager.UnloadSceneAsync(SceneManager.GetActiveScene().name), Is.False);
                Assert.That(willLoadCount, Is.EqualTo(1));
                Assert.That(willUnloadCount, Is.EqualTo(0));

                cts.Cancel();
                var threw = false;
                try
                {
                    await inFlightTask;
                }
                catch (OperationCanceledException)
                {
                    threw = true;
                }

                Assert.That(threw, Is.True);
                Assert.That(JexSceneManager.IsLoading, Is.False);
            });

        [UnityTest]
        public IEnumerator LoadSceneAsyncReleasesLockWhenCommitThrowsInEditMode() =>
            TaskTestExtensions.Run(async () =>
            {
                var threw = false;
                try
                {
                    await JexSceneManager.LoadSceneAsync("NonExistentScene_XYZ", isAdditive: true);
                }
                catch (InvalidOperationException)
                {
                    threw = true;
                }

                Assert.That(threw, Is.True);
                Assert.That(JexSceneManager.IsLoading, Is.False);
            });

        [UnityTest]
        public IEnumerator UnloadSceneAsyncRejectsInvalidMissingAndLastLoadedSceneBeforeWillUnload() =>
            TaskTestExtensions.Run(async () =>
            {
                var willUnloadCount = 0;
                JexEventBus.Global.SubscribeAsync<JexSceneWillUnloadEvent>((_, _) =>
                {
                    willUnloadCount++;
                    return Task.CompletedTask;
                });

                Assert.That(await JexSceneManager.UnloadSceneAsync(null), Is.False);
                Assert.That(await JexSceneManager.UnloadSceneAsync(string.Empty), Is.False);
                Assert.That(await JexSceneManager.UnloadSceneAsync("   "), Is.False);
                Assert.That(await JexSceneManager.UnloadSceneAsync("NonExistentScene_XYZ"), Is.False);

                using var cts = new CancellationTokenSource();
                cts.Cancel();

                var threw = false;
                try
                {
                    await JexSceneManager.UnloadSceneAsync("NonExistentScene_XYZ", cancellationToken: cts.Token);
                }
                catch (OperationCanceledException)
                {
                    threw = true;
                }

                Assert.That(threw, Is.True);

                var activeScene = SceneManager.GetActiveScene();
                if (SceneManager.loadedSceneCount <= 1 && !string.IsNullOrEmpty(activeScene.name))
                {
                    Assert.That(await JexSceneManager.UnloadSceneAsync(activeScene.name), Is.False);
                }

                Assert.That(JexSceneManager.IsLoading, Is.False);
                Assert.That(willUnloadCount, Is.EqualTo(0));
            });
    }
}
