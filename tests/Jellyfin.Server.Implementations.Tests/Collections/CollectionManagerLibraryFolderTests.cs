using System;
using System.IO;
using System.Threading.Tasks;
using Emby.Server.Implementations.Collections;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Collections;

public sealed class CollectionManagerLibraryFolderTests : IDisposable
{
    private readonly string _dataPath;
    private readonly IItemRepository _previousItemRepository;
    private readonly Mock<ILibraryManager> _libraryManagerMock;
    private readonly CollectionManager _collectionManager;

    public CollectionManagerLibraryFolderTests()
    {
        _dataPath = Path.Combine(Path.GetTempPath(), "jellyfin-18625-" + Guid.NewGuid().ToString("N"));

        _previousItemRepository = BaseItem.ItemRepository;
        var itemRepository = new Mock<IItemRepository>();
        itemRepository.Setup(x => x.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns(Array.Empty<BaseItem>());
        BaseItem.ItemRepository = itemRepository.Object;

        _libraryManagerMock = new Mock<ILibraryManager>();
        _libraryManagerMock.SetupGet(x => x.RootFolder).Returns(new AggregateFolder { Children = [] });
        _libraryManagerMock.Setup(x => x.GetVirtualFolders()).Returns([]);

        var appPathsMock = new Mock<IApplicationPaths>();
        appPathsMock.SetupGet(x => x.DataPath).Returns(_dataPath);

        var localizationManagerMock = new Mock<ILocalizationManager>();
        localizationManagerMock.Setup(x => x.GetServerLocalizedString(It.IsAny<string>())).Returns("Collections");

        _collectionManager = new CollectionManager(
            _libraryManagerMock.Object,
            appPathsMock.Object,
            localizationManagerMock.Object,
            Mock.Of<IFileSystem>(),
            Mock.Of<ILibraryMonitor>(),
            NullLoggerFactory.Instance,
            Mock.Of<IProviderManager>(),
            Mock.Of<ILinkedChildrenService>());
    }

    public void Dispose()
    {
        BaseItem.ItemRepository = _previousItemRepository;

        if (Directory.Exists(_dataPath))
        {
            Directory.Delete(_dataPath, true);
        }
    }

    [Fact]
    public async Task GetCollectionsFolder_AddsBoxSetsLibraryWithoutScan()
    {
        await _collectionManager.GetCollectionsFolder(true);

        _libraryManagerMock.Verify(
            x => x.AddVirtualFolder("Collections", CollectionTypeOptions.boxsets, It.IsAny<LibraryOptions>(), false),
            Times.Once);
    }
}
