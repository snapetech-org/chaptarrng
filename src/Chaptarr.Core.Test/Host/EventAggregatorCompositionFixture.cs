using DryIoc;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common;
using NzbDrone.Common.Composition.Extensions;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Host;

namespace Chaptarr.Core.Test.Host
{
    [TestFixture]
    public class EventAggregatorCompositionFixture
    {
        [Test]
        public void should_register_event_aggregator_explicitly()
        {
            using var container = new Container(rules => rules.WithNzbDroneRules());
            container.RegisterInstance(LogManager.GetLogger(nameof(EventAggregatorCompositionFixture)));
            container.RegisterInstance<IServiceFactory>(Mock.Of<IServiceFactory>());
            container.RegisterInstance(Mock.Of<IEventAggregator>());

            Bootstrap.RegisterEventAggregator(container);

            Assert.That(container.Resolve<IEventAggregator>(), Is.TypeOf<EventAggregator>());
        }
    }
}
