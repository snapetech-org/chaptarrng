using System.Threading;
using Moq;
using NLog;
using NLog.Config;
using NUnit.Framework;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.ProgressMessaging;

namespace Chaptarr.Core.Test.Messaging
{
    [TestFixture]
    public class ProgressMessageTargetFixture
    {
        private sealed class ProgressCommand : Command
        {
        }

        private sealed class TestTarget : ProgressMessageTarget
        {
            public TestTarget(IEventAggregator events, IManageCommandQueue queue)
                : base(events, queue)
            {
            }

            public bool HoldsTargetLock => Monitor.IsEntered(SyncRoot);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_release_logging_lock_before_publishing_progress(bool batch)
        {
            var events = new Mock<IEventAggregator>();
            var queue = new Mock<IManageCommandQueue>();
            using var factory = new LogFactory();
            var target = new TestTarget(events.Object, queue.Object);
            var config = new LoggingConfiguration(factory);
            config.AddRuleForAllLevels(target);
            factory.Configuration = config;
            var command = new CommandModel { Body = new ProgressCommand { SendUpdatesToClient = true } };
            bool? lockedDuringWrite = null;
            bool? lockedDuringPublish = null;
            queue.Setup(q => q.SetProgressMessage(command, "progress"))
                 .Callback(() => lockedDuringWrite = target.HoldsTargetLock);
            events.Setup(e => e.PublishEvent(It.Is<CommandUpdatedEvent>(x => x.Command == command)))
                  .Callback(() => lockedDuringPublish = target.HoldsTargetLock);

            var previous = ProgressMessageContext.CommandModel;
            try
            {
                ProgressMessageContext.CommandModel = command;
                var entry = new LogEventInfo(LogLevel.Info, "test", "progress");
                entry.Properties["Status"] = true;
                var completed = 0;
                var logEvent = entry.WithContinuation(error =>
                {
                    Assert.That(error, Is.Null);
                    completed++;
                });
                if (batch)
                {
                    target.WriteAsyncLogEvents(new[] { logEvent });
                }
                else
                {
                    target.WriteAsyncLogEvent(logEvent);
                }

                Assert.That(completed, Is.EqualTo(1));
                Assert.That(lockedDuringWrite, Is.True);
                Assert.That(lockedDuringPublish, Is.False);
            }
            finally
            {
                ProgressMessageContext.CommandModel = previous;
            }
        }
    }
}
