using System;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.XbmcMetadata.Savers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Jellyfin.XbmcMetadata.Tests.Savers
{
    public sealed class MovieNfoSaverTests : IDisposable
    {
        private readonly Mock<ILibraryManager> _libraryManagerMock = new();
        private readonly IMediaSourceManager? _previousMediaSourceManager;
        private readonly IRecordingsManager? _previousRecordingsManager;
        private readonly MovieNfoSaver _saver;

        public MovieNfoSaverTests()
        {
            _previousMediaSourceManager = BaseItem.MediaSourceManager;
            BaseItem.MediaSourceManager = Mock.Of<IMediaSourceManager>(m => m.GetPathProtocol(It.IsAny<string>()) == MediaProtocol.File);
            _previousRecordingsManager = Video.RecordingsManager;
            Video.RecordingsManager = Mock.Of<IRecordingsManager>();

            var configurationManager = new Mock<IServerConfigurationManager>();
            configurationManager.Setup(c => c.GetConfiguration("xbmcmetadata")).Returns(new XbmcMetadataOptions());

            _saver = new MovieNfoSaver(
                Mock.Of<IFileSystem>(),
                configurationManager.Object,
                _libraryManagerMock.Object,
                Mock.Of<IUserManager>(),
                Mock.Of<IUserDataManager>(),
                Mock.Of<ILogger<MovieNfoSaver>>());
        }

        public void Dispose()
        {
            BaseItem.MediaSourceManager = _previousMediaSourceManager!;
            Video.RecordingsManager = _previousRecordingsManager!;
        }

        [Fact]
        public void IsEnabledFor_StackedAdditionalPart_ReturnsFalse()
        {
            var owner = new Video
            {
                Id = Guid.NewGuid(),
                Path = "/media/shows/Show/Show S01E01 Part 1.mkv",
                AdditionalParts = ["/media/shows/Show/Show S01E01 Part 2.mkv"]
            };
            var part = new Video
            {
                Id = Guid.NewGuid(),
                Path = "/media/shows/Show/Show S01E01 Part 2.mkv",
                OwnerId = owner.Id
            };
            SetupItems(owner);

            Assert.False(_saver.IsEnabledFor(part, ItemUpdateType.MetadataDownload));
        }

        [Fact]
        public void IsEnabledFor_Movie_ReturnsTrue()
        {
            var movie = new Movie
            {
                Id = Guid.NewGuid(),
                Path = "/media/movies/Movie (2001)/Movie (2001).mkv"
            };
            SetupItems();

            Assert.True(_saver.IsEnabledFor(movie, ItemUpdateType.MetadataDownload));
        }

        [Fact]
        public void IsEnabledFor_AlternateVersionMovie_ReturnsTrue()
        {
            var owner = new Movie
            {
                Id = Guid.NewGuid(),
                Path = "/media/movies/Movie (2001)/Movie (2001).mkv"
            };
            var alternate = new Movie
            {
                Id = Guid.NewGuid(),
                Path = "/media/movies/Movie (2001)/Movie (2001) - Extended.mkv",
                OwnerId = owner.Id,
                PrimaryVersionId = owner.Id
            };
            SetupItems(owner);

            Assert.True(_saver.IsEnabledFor(alternate, ItemUpdateType.MetadataDownload));
        }

        private void SetupItems(params BaseItem[] items)
        {
            _libraryManagerMock
                .Setup(l => l.GetItemById(It.IsAny<Guid>()))
                .Returns<Guid>(id => Array.Find(items, i => i.Id.Equals(id)));
        }
    }
}
