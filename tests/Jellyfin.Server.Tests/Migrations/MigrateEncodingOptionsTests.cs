using System;
using System.IO;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;
using Emby.Server.Implementations;
using Jellyfin.Server.Migrations.PreStartupRoutines;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Server.Tests.Migrations;

public sealed class MigrateEncodingOptionsTests : IDisposable
{
    private readonly string _configurationDirectory;
    private readonly string _encodingConfigurationPath;
    private readonly MigrateEncodingOptions _migration;

    public MigrateEncodingOptionsTests()
    {
        _configurationDirectory = Directory.CreateTempSubdirectory("jellyfin-migration-test-").FullName;
        _encodingConfigurationPath = Path.Combine(_configurationDirectory, "encoding.xml");

        var applicationPaths = new ServerApplicationPaths(
            _configurationDirectory,
            _configurationDirectory,
            _configurationDirectory,
            _configurationDirectory,
            _configurationDirectory);
        _migration = new MigrateEncodingOptions(applicationPaths, NullLoggerFactory.Instance);
    }

    [Fact]
    public async Task PerformAsync_KeepsDeinterlaceMethodAndTonemappingRange()
    {
        const string Configuration = """
            <?xml version="1.0" encoding="utf-8"?>
            <EncodingOptions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <TonemappingRange>pc</TonemappingRange>
              <DeinterlaceMethod>bwdif</DeinterlaceMethod>
            </EncodingOptions>
            """;
        await File.WriteAllTextAsync(_encodingConfigurationPath, Configuration, TestContext.Current.CancellationToken);

        await _migration.PerformAsync(TestContext.Current.CancellationToken);

        var serializer = new XmlSerializer(typeof(EncodingOptions));
        using var reader = XmlReader.Create(_encodingConfigurationPath);
        var encodingOptions = Assert.IsType<EncodingOptions>(serializer.Deserialize(reader));
        Assert.Equal(DeinterlaceMethod.bwdif, encodingOptions.DeinterlaceMethod);
        Assert.Equal(TonemappingRange.pc, encodingOptions.TonemappingRange);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<DeinterlaceMethod>unknown</DeinterlaceMethod>")]
    public async Task PerformAsync_DefaultsDeinterlaceMethodToYadifWhenMissingOrInvalid(string deinterlaceMethod)
    {
        var configuration = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <EncodingOptions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <TonemappingRange>pc</TonemappingRange>
              {deinterlaceMethod}
            </EncodingOptions>
            """;
        await File.WriteAllTextAsync(_encodingConfigurationPath, configuration, TestContext.Current.CancellationToken);

        await _migration.PerformAsync(TestContext.Current.CancellationToken);

        var serializer = new XmlSerializer(typeof(EncodingOptions));
        using var reader = XmlReader.Create(_encodingConfigurationPath);
        var encodingOptions = Assert.IsType<EncodingOptions>(serializer.Deserialize(reader));
        Assert.Equal(DeinterlaceMethod.yadif, encodingOptions.DeinterlaceMethod);
        Assert.Equal(TonemappingRange.pc, encodingOptions.TonemappingRange);
    }

    public void Dispose()
    {
        Directory.Delete(_configurationDirectory, true);
    }
}
