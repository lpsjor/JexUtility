using Jex.Utility.Messaging;

namespace Jex.Utility.Scene
{
    public readonly struct JexSceneWillLoadEvent : IJexAsyncEvent
    {
        public readonly string SceneName;
        public readonly bool IsAdditive;

        public JexSceneWillLoadEvent(string sceneName, bool isAdditive)
        {
            SceneName = sceneName;
            IsAdditive = isAdditive;
        }
    }

    public readonly struct JexSceneLoadedEvent : IJexAsyncEvent
    {
        public readonly string SceneName;
        public readonly bool IsAdditive;

        public JexSceneLoadedEvent(string sceneName, bool isAdditive)
        {
            SceneName = sceneName;
            IsAdditive = isAdditive;
        }
    }

    public readonly struct JexSceneLoadProgressEvent : IJexSyncEvent
    {
        public readonly string SceneName;
        public readonly bool IsAdditive;
        public readonly float Progress;

        public JexSceneLoadProgressEvent(string sceneName, bool isAdditive, float progress)
        {
            SceneName = sceneName;
            IsAdditive = isAdditive;
            Progress = progress;
        }
    }

    public readonly struct JexSceneWillUnloadEvent : IJexAsyncEvent
    {
        public readonly string SceneName;

        public JexSceneWillUnloadEvent(string sceneName)
        {
            SceneName = sceneName;
        }
    }

    public readonly struct JexSceneUnloadedEvent : IJexAsyncEvent
    {
        public readonly string SceneName;

        public JexSceneUnloadedEvent(string sceneName)
        {
            SceneName = sceneName;
        }
    }
}