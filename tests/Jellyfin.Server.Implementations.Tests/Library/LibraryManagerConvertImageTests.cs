using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using AutoFixture;
using AutoFixture.AutoMoq;
using Emby.Naming.Common;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;
using ServerLibraryManager = Emby.Server.Implementations.Library.LibraryManager;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class LibraryManagerConvertImageTests
{
    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task ConvertImageToLocal_RejectedDownload_KeepsTheResponseAsInnerException(HttpStatusCode status)
    {
        // The Live TV guide reads the provider's error body off the inner exception to stop
        // requesting images from an account that is refusing them.
        const string Body = "{\"response\":\"MAX_IMAGE_DOWNLOADS\",\"code\":5002}";
        var rejection = new HttpResponseBodyException("test", status, Body);

        var fixture = new Fixture().Customize(new AutoMoqCustomization());
        fixture.Register(() => new NamingOptions());
        var configuration = fixture.Freeze<Mock<IServerConfigurationManager>>();
        configuration.Setup(c => c.Configuration).Returns(new ServerConfiguration());
        configuration.Setup(c => c.ApplicationPaths.ProgramDataPath).Returns("/data");
        var providerManager = fixture.Freeze<Mock<IProviderManager>>();
        providerManager.Setup(p => p.SaveImage(It.IsAny<BaseItem>(), It.IsAny<string>(), It.IsAny<ImageType>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(rejection);
        var manager = fixture.Create<ServerLibraryManager>();

        var item = new Movie { Id = Guid.NewGuid(), Name = "Test" };
        var image = new ItemImageInfo { Path = "https://example.com/image.jpg", Type = ImageType.Primary };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.ConvertImageToLocal(item, image, 0, removeOnFailure: false));

        Assert.Same(rejection, ex.InnerException);
    }

    [Fact]
    public async Task UpdateImagesAsync_ImageDownloadTimesOut_DoesNotThrow()
    {
        var (manager, persistence) = CreateManagerFailingToSaveImage(new TaskCanceledException("timeout", new TimeoutException()));

        var image = new ItemImageInfo { Path = "https://example.com/image.jpg", Type = ImageType.Primary };
        var item = new LiveTvChannel { Id = Guid.NewGuid(), Name = "Test", ImageInfos = [image] };

        await manager.UpdateImagesAsync(item, forceUpdate: true);

        Assert.Contains(item.ImageInfos, i => i.Path == image.Path);
        persistence.Verify(p => p.SaveImagesAsync(item, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateImagesAsync_ImageDownloadCancelled_Propagates()
    {
        var (manager, _) = CreateManagerFailingToSaveImage(new TaskCanceledException("cancelled"));

        var image = new ItemImageInfo { Path = "https://example.com/image.jpg", Type = ImageType.Primary };
        var item = new LiveTvChannel { Id = Guid.NewGuid(), Name = "Test", ImageInfos = [image] };

        await Assert.ThrowsAsync<TaskCanceledException>(() => manager.UpdateImagesAsync(item, forceUpdate: true));
    }

    private static (ServerLibraryManager Manager, Mock<IItemPersistenceService> Persistence) CreateManagerFailingToSaveImage(Exception saveImageException)
    {
        var fixture = new Fixture().Customize(new AutoMoqCustomization());
        fixture.Register(() => new NamingOptions());
        var configuration = fixture.Freeze<Mock<IServerConfigurationManager>>();
        configuration.Setup(c => c.Configuration).Returns(new ServerConfiguration());
        configuration.Setup(c => c.ApplicationPaths.ProgramDataPath).Returns("/data");
        var providerManager = fixture.Freeze<Mock<IProviderManager>>();
        providerManager.Setup(p => p.SaveImage(It.IsAny<BaseItem>(), It.IsAny<string>(), It.IsAny<ImageType>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(saveImageException);
        var persistence = fixture.Freeze<Mock<IItemPersistenceService>>();
        var manager = fixture.Create<ServerLibraryManager>();

        return (manager, persistence);
    }
}
