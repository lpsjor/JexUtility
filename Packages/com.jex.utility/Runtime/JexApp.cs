using Jex.Utility.Messaging;
using UnityEngine;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace Jex.Utility.App
{
    public static class JexApp
    {
        private static LifecycleHook _instance;

        public static bool IsPaused { get; private set; }
        public static bool HasFocus { get; private set; } = true;
        public static bool IsQuitting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            _instance = null;
            IsPaused = false;
            HasFocus = true;
            IsQuitting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (_instance != null || !Application.isPlaying) return;

            HasFocus = Application.isFocused;

            var gameObject = new GameObject(nameof(JexApp))
            {
                hideFlags = HideFlags.HideInHierarchy
            };
            Object.DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<LifecycleHook>();
        }

        internal static void ResetForTesting()
        {
            if (_instance != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(_instance.gameObject);
                else
                    Object.DestroyImmediate(_instance.gameObject);

                _instance = null;
            }

            IsPaused = false;
            HasFocus = true;
            IsQuitting = false;
        }

        internal static void SetPaused(bool isPaused)
        {
            if (isPaused == IsPaused) return;

            IsPaused = isPaused;
            JexEventBus.Global.Publish(new JexAppPausedEvent(isPaused));
        }

        internal static void SetFocused(bool hasFocus)
        {
            if (hasFocus == HasFocus) return;

            HasFocus = hasFocus;
            JexEventBus.Global.Publish(new JexAppFocusChangedEvent(hasFocus));
        }

        internal static void NotifyQuitting()
        {
            if (IsQuitting) return;

            IsQuitting = true;
            JexEventBus.Global.Publish(new JexAppQuittingEvent());
        }

        [Preserve]
        private sealed class LifecycleHook : MonoBehaviour
        {
            private void OnDestroy()
            {
                if (_instance == this) _instance = null;
            }

            private void OnApplicationFocus(bool hasFocus)
            {
                SetFocused(hasFocus);
            }

            private void OnApplicationPause(bool pauseStatus)
            {
                SetPaused(pauseStatus);
            }

            private void OnApplicationQuit()
            {
                NotifyQuitting();
            }
        }
    }
}