using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.LiveTv.IO;
using MediaBrowser.Common.Net;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using Xunit;

namespace Jellyfin.LiveTv.Tests
{
    public sealed class DirectRecorderTests : IDisposable
    {
        private const string SourceUrl = "https://tuner.example.com/ch1.ts";

        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "jellyfin-directrecorder-tests-" + Guid.NewGuid().ToString("N"));
        private readonly Mock<IStreamHelper> _streamHelper = new();

        private HttpStatusCode _responseStatus = HttpStatusCode.OK;
        private string? _requestUserAgent;

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Fact]
        public async Task Record_SendsRequiredHttpHeaders()
        {
            var mediaSource = CreateMediaSource();
            mediaSource.RequiredHttpHeaders["User-Agent"] = "tuner-ua";

            await CreateRecorder().Record(null, mediaSource, Path.Combine(_tempDir, "recording.ts"), TimeSpan.FromSeconds(10), () => { }, CancellationToken.None);

            Assert.Equal("tuner-ua", _requestUserAgent);
        }

        [Fact]
        public async Task Record_NonSuccessStatus_ThrowsBeforeCreatingFile()
        {
            _responseStatus = HttpStatusCode.Forbidden;
            var targetFile = Path.Combine(_tempDir, "recording.ts");
            var started = false;

            await Assert.ThrowsAsync<HttpRequestException>(() => CreateRecorder().Record(
                null,
                CreateMediaSource(),
                targetFile,
                TimeSpan.FromSeconds(10),
                () => started = true,
                CancellationToken.None));

            Assert.False(started);
            Assert.False(File.Exists(targetFile));
        }

        private static MediaSourceInfo CreateMediaSource()
        {
            return new MediaSourceInfo
            {
                Path = SourceUrl,
                Protocol = MediaProtocol.Http
            };
        }

        private DirectRecorder CreateRecorder()
        {
            var messageHandler = new Mock<HttpMessageHandler>();
            messageHandler.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
                .Returns<HttpRequestMessage, CancellationToken>((request, _) =>
                {
                    _requestUserAgent = request.Headers.TryGetValues("User-Agent", out var values) ? string.Join(',', values) : null;

                    return Task.FromResult(new HttpResponseMessage(_responseStatus)
                    {
                        Content = new StreamContent(new MemoryStream())
                    });
                });

            var httpClientFactory = new Mock<IHttpClientFactory>();
            httpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>()))
                .Returns(() => new HttpClient(messageHandler.Object));

            _streamHelper.Setup(x => x.CopyUntilCancelled(It.IsAny<Stream>(), It.IsAny<Stream>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            return new DirectRecorder(NullLogger<DirectRecorder>.Instance, httpClientFactory.Object, _streamHelper.Object);
        }
    }
}
