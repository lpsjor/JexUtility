using Jex.Utility.Messaging;

namespace Jex.Utility.App
{
    public readonly struct JexAppPausedEvent : IJexSyncEvent
    {
        public readonly bool IsPaused;

        public JexAppPausedEvent(bool isPaused)
        {
            IsPaused = isPaused;
        }
    }

    public readonly struct JexAppFocusChangedEvent : IJexSyncEvent
    {
        public readonly bool HasFocus;

        public JexAppFocusChangedEvent(bool hasFocus)
        {
            HasFocus = hasFocus;
        }
    }

    public readonly struct JexAppQuittingEvent : IJexSyncEvent
    {
    }
}