using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.LiveTv;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Jellyfin.LiveTv.Tests
{
    public sealed class LiveTvMediaSourceProviderTests
    {
        private const string ServiceName = "Test Live TV Service";
        private const string MediaSourceId = "source-1";

        [Fact]
        public async Task OpenMediaSource_DifferentStreamInstancesOfSameChannel_GetDifferentLiveStreamIds()
        {
            var channelId = Guid.NewGuid();
            var provider = CreateProvider(channelId, CreateLiveStream(), CreateLiveStream());

            var first = await OpenMediaSource(provider, channelId);
            var second = await OpenMediaSource(provider, channelId);

            Assert.NotEqual(first.MediaSource.LiveStreamId, second.MediaSource.LiveStreamId);
        }

        [Fact]
        public async Task OpenMediaSource_SameSharedStreamInstance_GetsSameLiveStreamId()
        {
            var channelId = Guid.NewGuid();
            var sharedStream = CreateLiveStream();
            var provider = CreateProvider(channelId, sharedStream, sharedStream);

            var first = await OpenMediaSource(provider, channelId);
            var second = await OpenMediaSource(provider, channelId);

            Assert.Equal(first.MediaSource.LiveStreamId, second.MediaSource.LiveStreamId);
        }

        private static Task<ILiveStream> OpenMediaSource(LiveTvMediaSourceProvider provider, Guid channelId)
        {
            return provider.OpenMediaSource($"LiveTvChannel_{channelId:N}_{MediaSourceId}", new List<ILiveStream>(), CancellationToken.None);
        }

        private static LiveTvMediaSourceProvider CreateProvider(Guid channelId, params ILiveStream[] openedStreams)
        {
            var channel = new LiveTvChannel
            {
                Id = channelId,
                ChannelType = ChannelType.TV,
                ServiceName = ServiceName,
                ExternalId = "channel-1"
            };

            var libraryManager = new Mock<ILibraryManager>();
            libraryManager.Setup(x => x.GetItemById(channelId)).Returns(channel);

            var openQueue = new Queue<ILiveStream>(openedStreams);
            var service = new Mock<ILiveTvService>();
            service.As<ISupportsDirectStreamProvider>()
                .Setup(x => x.GetChannelStreamWithDirectStreamProvider(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<ILiveStream>>(), It.IsAny<CancellationToken>()))
                .Returns(() => Task.FromResult(openQueue.Dequeue()));
            service.SetupGet(x => x.Name).Returns(ServiceName);

            return new LiveTvMediaSourceProvider(
                Mock.Of<ILogger<LiveTvMediaSourceProvider>>(),
                Mock.Of<IServerApplicationHost>(),
                Mock.Of<IRecordingsManager>(),
                Mock.Of<IMediaSourceManager>(),
                libraryManager.Object,
                new[] { service.Object });
        }

        private static ILiveStream CreateLiveStream()
        {
            var liveStream = new Mock<ILiveStream>();
            liveStream.SetupGet(x => x.UniqueId).Returns(Guid.NewGuid().ToString("N"));
            liveStream.SetupGet(x => x.MediaSource).Returns(new MediaSourceInfo { Id = MediaSourceId });
            return liveStream.Object;
        }
    }
}
