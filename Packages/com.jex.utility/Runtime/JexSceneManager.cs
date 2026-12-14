using System.Threading;
using System.Threading.Tasks;
using Jex.Utility.Logging;
using Jex.Utility.Messaging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jex.Utility.Scene
{
    public static class JexSceneManager
    {
        private const string LogTag = "JexSceneManager";

        public static bool IsLoading { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            IsLoading = false;
        }

        internal static void ResetForTesting()
        {
            IsLoading = false;
        }

        public static async Task<bool> LoadSceneAsync(
            string sceneName,
            bool isAdditive = false,
            bool setActive = false,
            bool unloadUnusedAssets = false,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsLoading || string.IsNullOrWhiteSpace(sceneName)) return false;

            IsLoading = true;

            try
            {
                await JexEventBus.Global.PublishAsync(new JexSceneWillLoadEvent(sceneName, isAdditive),
                    cancellationToken);

                var operation =
                    SceneManager.LoadSceneAsync(sceneName, isAdditive ? LoadSceneMode.Additive : LoadSceneMode.Single);

                if (operation == null)
                {
                    JexLog.Error(LogTag, $"Failed to start loading scene '{sceneName}'.");
                    return false;
                }

                var lastProgress = -1f;

                while (!operation.isDone)
                {
                    var progress = operation.progress;
                    if (progress > lastProgress)
                    {
                        lastProgress = progress;
                        JexEventBus.Global.Publish(new JexSceneLoadProgressEvent(sceneName, isAdditive, progress));
                    }

                    await Awaitable.NextFrameAsync();
                }

                if (lastProgress < 1f)
                    JexEventBus.Global.Publish(new JexSceneLoadProgressEvent(sceneName, isAdditive, 1f));

                if (setActive && TryGetLoadedScene(sceneName, out var loadedScene))
                    SceneManager.SetActiveScene(loadedScene);

                if (unloadUnusedAssets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await WaitOperationAsync(Resources.UnloadUnusedAssets(), cancellationToken);
                }

                await JexEventBus.Global.PublishAsync(new JexSceneLoadedEvent(sceneName, isAdditive),
                    cancellationToken);
            }
            finally
            {
                IsLoading = false;
            }

            return true;
        }

        public static async Task<bool> UnloadSceneAsync(
            string sceneName,
            bool unloadUnusedAssets = false,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsLoading || SceneManager.loadedSceneCount <= 1 || !TryGetLoadedScene(sceneName, out var scene))
                return false;

            IsLoading = true;

            try
            {
                await JexEventBus.Global.PublishAsync(new JexSceneWillUnloadEvent(scene.name), cancellationToken);

                var operation = SceneManager.UnloadSceneAsync(scene);

                if (operation == null)
                {
                    JexLog.Error(LogTag, $"Failed to start unloading scene '{scene.name}'.");
                    return false;
                }

                await WaitOperationAsync(operation, cancellationToken);

                if (unloadUnusedAssets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await WaitOperationAsync(Resources.UnloadUnusedAssets(), cancellationToken);
                }

                await JexEventBus.Global.PublishAsync(new JexSceneUnloadedEvent(scene.name), cancellationToken);
            }
            finally
            {
                IsLoading = false;
            }

            return true;
        }

        private static async Task WaitOperationAsync(AsyncOperation operation, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            while (!operation.isDone)
                await Awaitable.NextFrameAsync(cancellationToken);
        }

        private static bool TryGetLoadedScene(string sceneName, out UnityEngine.SceneManagement.Scene scene)
        {
            scene = SceneManager.GetSceneByName(sceneName);

            if (!scene.IsValid()) scene = SceneManager.GetSceneByPath(sceneName);

            return scene.IsValid() && scene.isLoaded;
        }
    }
}