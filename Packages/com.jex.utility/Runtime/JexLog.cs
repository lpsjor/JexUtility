using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jex.Utility.Logging
{
    public enum JexLogLevel
    {
        Debug = 0,
        Warning = 1,
        Error = 2,
        Exception = 3,
        None = 4
    }

    public static class JexLog
    {
        private static int _logLevel = (int)GetDefaultLogLevel();

        public static JexLogLevel LogLevel
        {
            get => (JexLogLevel)Volatile.Read(ref _logLevel);
            set => Volatile.Write(ref _logLevel, (int)value);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            LogLevel = GetDefaultLogLevel();
        }

        private static JexLogLevel GetDefaultLogLevel()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return JexLogLevel.Debug;
#else
            return JexLogLevel.Error;
#endif
        }

        [Conditional("UNITY_EDITOR")]
        [Conditional("DEVELOPMENT_BUILD")]
        [HideInCallstack]
        public static void Caller(
            Object context = null,
            [CallerMemberName] string member = "",
            [CallerFilePath] string filePath = "")
        {
            if (JexLogLevel.Debug < LogLevel) return;

            var tag = string.IsNullOrEmpty(filePath)
                ? "Caller"
                : Path.GetFileNameWithoutExtension(filePath);
            Log(JexLogLevel.Debug, tag, member ?? string.Empty, context);
        }

        [Conditional("UNITY_EDITOR")]
        [Conditional("DEVELOPMENT_BUILD")]
        [HideInCallstack]
        public static void Debug(string tag, string message, Object context = null)
        {
            Log(JexLogLevel.Debug, tag, message, context);
        }

        [HideInCallstack]
        public static void Warning(string tag, string message, Object context = null)
        {
            Log(JexLogLevel.Warning, tag, message, context);
        }

        [HideInCallstack]
        public static void Error(string tag, string message, Object context = null)
        {
            Log(JexLogLevel.Error, tag, message, context);
        }

        [HideInCallstack]
        public static void Exception(Exception exception, Object context = null)
        {
            if (JexLogLevel.Exception < LogLevel) return;

            if (exception == null)
            {
                UnityEngine.Debug.LogError("[JexLog] Null exception logged.", context);
                return;
            }

            UnityEngine.Debug.LogException(exception, context);
        }

        [HideInCallstack]
        private static void Log(JexLogLevel level, string tag, string message, Object context)
        {
            if (level < LogLevel) return;

            var formatted = string.IsNullOrEmpty(tag) ? message ?? string.Empty : $"[{tag}] {message}";

            switch (level)
            {
                case JexLogLevel.Debug:
                    UnityEngine.Debug.Log(formatted, context);
                    break;
                case JexLogLevel.Warning:
                    UnityEngine.Debug.LogWarning(formatted, context);
                    break;
                case JexLogLevel.Error:
                    UnityEngine.Debug.LogError(formatted, context);
                    break;
            }
        }
    }
}