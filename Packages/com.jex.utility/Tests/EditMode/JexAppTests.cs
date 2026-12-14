using System.Collections.Generic;
using Jex.Utility.App;
using Jex.Utility.Messaging;
using NUnit.Framework;

namespace Jex.Utility.Tests
{
    public sealed class JexAppTests
    {
        [SetUp]
        public void SetUp()
        {
            JexEventBus.Global.Clear();
            JexApp.ResetForTesting();
        }

        [TearDown]
        public void TearDown()
        {
            JexEventBus.Global.Clear();
            JexApp.ResetForTesting();
        }

        [Test]
        public void SetPausedDeduplicatesRepeatedValues()
        {
            var events = new List<bool>();
            JexEventBus.Global.Subscribe<JexAppPausedEvent>(evt => events.Add(evt.IsPaused));

            JexApp.SetPaused(false);
            JexApp.SetPaused(true);
            JexApp.SetPaused(true);
            JexApp.SetPaused(false);
            JexApp.SetPaused(false);

            Assert.That(JexApp.IsPaused, Is.False);
            Assert.That(events, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void SetFocusedUpdatesHasFocusAndDeduplicates()
        {
            var events = new List<bool>();
            JexEventBus.Global.Subscribe<JexAppFocusChangedEvent>(evt => events.Add(evt.HasFocus));

            JexApp.SetFocused(true);
            JexApp.SetFocused(false);
            JexApp.SetFocused(false);
            JexApp.SetFocused(true);
            JexApp.SetFocused(true);

            Assert.That(JexApp.HasFocus, Is.True);
            Assert.That(events, Is.EqualTo(new[] { false, true }));
        }

        [Test]
        public void NotifyQuittingPublishesOnceUntilReset()
        {
            var quitCount = 0;
            JexEventBus.Global.Subscribe<JexAppQuittingEvent>(_ => quitCount++);

            JexApp.NotifyQuitting();
            JexApp.NotifyQuitting();

            Assert.That(JexApp.IsQuitting, Is.True);
            Assert.That(quitCount, Is.EqualTo(1));

            JexApp.ResetForTesting();
            Assert.That(JexApp.IsQuitting, Is.False);

            JexApp.NotifyQuitting();
            Assert.That(quitCount, Is.EqualTo(2));
        }
    }
}
