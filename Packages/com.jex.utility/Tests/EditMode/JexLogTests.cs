using System;
using System.Collections.Generic;
using Jex.Utility.Logging;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jex.Utility.Tests
{
    public sealed class JexLogTests
    {
        private JexLogLevel _originalLevel;
        private List<(LogType Type, string Message)> _captured;

        [SetUp]
        public void SetUp()
        {
            _originalLevel = JexLog.LogLevel;
            _captured = new List<(LogType, string)>();
            Application.logMessageReceived += OnLogReceived;
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= OnLogReceived;
            JexLog.LogLevel = _originalLevel;
        }

        [Test]
        public void LogLevelFiltersDebugWarningErrorExceptionAndNone()
        {
            JexLog.LogLevel = JexLogLevel.Debug;
            JexLog.Debug("Tag", "debug-msg");
            JexLog.Warning("Tag", "warn-msg");
            LogAssert.Expect(LogType.Error, "[Tag] error-msg");
            JexLog.Error("Tag", "error-msg");
            LogAssert.Expect(LogType.Exception, "InvalidOperationException: ex-msg");
            JexLog.Exception(new InvalidOperationException("ex-msg"));
            Assert.That(_captured.Count, Is.EqualTo(4));

            _captured.Clear();
            JexLog.LogLevel = JexLogLevel.Warning;
            JexLog.Debug("Tag", "suppressed-debug");
            JexLog.Warning("Tag", "kept-warn");
            Assert.That(_captured.Count, Is.EqualTo(1));
            Assert.That(_captured[0].Type, Is.EqualTo(LogType.Warning));

            _captured.Clear();
            JexLog.LogLevel = JexLogLevel.Error;
            JexLog.Debug("Tag", "suppressed-debug");
            JexLog.Warning("Tag", "suppressed-warn");
            LogAssert.Expect(LogType.Error, "[Tag] kept-error");
            JexLog.Error("Tag", "kept-error");
            Assert.That(_captured.Count, Is.EqualTo(1));
            Assert.That(_captured[0].Type, Is.EqualTo(LogType.Error));

            _captured.Clear();
            JexLog.LogLevel = JexLogLevel.Exception;
            JexLog.Debug("Tag", "suppressed-debug");
            JexLog.Warning("Tag", "suppressed-warn");
            JexLog.Error("Tag", "suppressed-error");
            LogAssert.Expect(LogType.Exception, "InvalidOperationException: kept-ex");
            JexLog.Exception(new InvalidOperationException("kept-ex"));
            Assert.That(_captured.Count, Is.EqualTo(1));
            Assert.That(_captured[0].Type, Is.EqualTo(LogType.Exception));

            _captured.Clear();
            JexLog.LogLevel = JexLogLevel.None;
            JexLog.Debug("Tag", "suppressed");
            JexLog.Warning("Tag", "suppressed");
            JexLog.Error("Tag", "suppressed");
            JexLog.Exception(new InvalidOperationException("suppressed"));
            JexLog.Exception(null);
            Assert.That(_captured.Count, Is.EqualTo(0));
        }

        [Test]
        public void ExceptionHandlesNullAndNonNullPayloads()
        {
            JexLog.LogLevel = JexLogLevel.Debug;

            LogAssert.Expect(LogType.Error, "[JexLog] Null exception logged.");
            JexLog.Exception(null);

            LogAssert.Expect(LogType.Exception, "ArgumentException: bad-arg");
            JexLog.Exception(new ArgumentException("bad-arg"));
        }

        [Test]
        public void CallerRespectsLogLevelThreshold()
        {
            JexLog.LogLevel = JexLogLevel.Warning;
            JexLog.Caller();
            Assert.That(_captured.Count, Is.EqualTo(0));

            JexLog.LogLevel = JexLogLevel.Debug;
            JexLog.Caller();
            Assert.That(_captured.Count, Is.EqualTo(1));
            Assert.That(_captured[0].Type, Is.EqualTo(LogType.Log));
            Assert.That(_captured[0].Message, Does.Contain(nameof(JexLogTests)));
            Assert.That(_captured[0].Message, Does.Contain(nameof(CallerRespectsLogLevelThreshold)));
        }

        private void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            _captured.Add((type, condition));
        }
    }
}
