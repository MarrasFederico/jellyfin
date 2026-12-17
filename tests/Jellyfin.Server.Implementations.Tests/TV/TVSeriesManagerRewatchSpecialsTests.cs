using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Server.Implementations.TV;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Querying;
using Moq;
using Xunit;
using Episode = MediaBrowser.Controller.Entities.TV.Episode;

namespace Jellyfin.Server.Implementations.Tests.TV;

[Collection("LibraryManagerTests")]
public sealed class TVSeriesManagerRewatchSpecialsTests : IDisposable
{
    private const string SeriesKey = "rewatch-series";

    private static readonly DateTime _firstEpisodeDate = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _secondEpisodeDate = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _finaleDate = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

    private readonly ILibraryManager? _previousLibraryManager;
    private readonly Mock<ILibraryManager> _libraryManager = new();
    private readonly Mock<IUserDataManager> _userDataManager = new();
    private readonly Mock<IServerConfigurationManager> _configurationManager = new();
    private readonly Dictionary<Guid, UserItemData> _userData = [];
    private readonly User _user = new("test", "default", "default");

    public TVSeriesManagerRewatchSpecialsTests()
    {
        _previousLibraryManager = BaseItem.LibraryManager;

        // Resolves the (empty) alternate versions of the episodes
        BaseItem.LibraryManager = _libraryManager.Object;

        _configurationManager.SetupGet(m => m.Configuration).Returns(new ServerConfiguration { DisplaySpecialsWithinSeasons = true });

        _userDataManager
            .Setup(m => m.GetUserData(_user, It.IsAny<BaseItem>()))
            .Returns((User _, BaseItem item) => GetUserData(item));

        _userDataManager
            .Setup(m => m.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), _user))
            .Returns((IReadOnlyList<BaseItem> items, User _) => items.ToDictionary(item => item.Id, GetUserData));

        _libraryManager
            .Setup(m => m.GetNextUpSeriesKeys(It.IsAny<InternalItemsQuery>(), It.IsAny<IReadOnlyCollection<BaseItem>>(), It.IsAny<DateTime>()))
            .Returns(new[] { SeriesKey });

        _libraryManager
            .Setup(m => m.Sort(
                It.IsAny<IEnumerable<BaseItem>>(),
                It.IsAny<User?>(),
                It.IsAny<IEnumerable<(ItemSortBy OrderBy, SortOrder SortOrder)>>()))
            .Returns((IEnumerable<BaseItem> items, User? _, IEnumerable<(ItemSortBy OrderBy, SortOrder SortOrder)> _) => items.OrderBy(AiredOrder));
    }

    public void Dispose()
    {
        BaseItem.LibraryManager = _previousLibraryManager!;
    }

    [Fact]
    public void GetNextUp_SpecialPlayedAfterFinale_RewatchingReturnsNothing()
    {
        var first = CreateEpisode(1, 1);
        var second = CreateEpisode(1, 2);
        var finale = CreateEpisode(1, 3);
        var special = CreateSpecialAfterSeason(1);
        Play(first, _firstEpisodeDate);
        Play(second, _secondEpisodeDate);
        Play(finale, _finaleDate);
        Play(special, _finaleDate.AddDays(1));

        SetBatch(new NextUpEpisodeBatchResult
        {
            LastWatched = finale,
            LastWatchedForRewatching = finale,
            Specials = [special]
        });

        var result = GetNextUp();

        Assert.Empty(result.Items);
    }

    [Fact]
    public void GetNextUp_MidSeasonSpecialPlayedAfterAnchor_RewatchingOffersNextPlayedEpisode()
    {
        var first = CreateEpisode(1, 1);
        var second = CreateEpisode(1, 2);
        var finale = CreateEpisode(1, 3);
        var special = CreateSpecialBeforeEpisode(1, 3);
        var anchorDate = _secondEpisodeDate.AddDays(4);
        Play(first, _firstEpisodeDate);
        Play(second, anchorDate);
        Play(finale, _finaleDate);
        Play(special, anchorDate.AddDays(1));

        SetBatch(new NextUpEpisodeBatchResult
        {
            LastWatched = finale,
            LastWatchedForRewatching = second,
            NextPlayedForRewatching = finale,
            Specials = [special]
        });

        var result = GetNextUp();

        Assert.Equal([finale.Id], result.Items.Select(item => item.Id));
    }

    [Fact]
    public void GetNextUp_SpecialPlayedBeforeAnchor_RewatchingOffersSpecial()
    {
        var first = CreateEpisode(1, 1);
        var second = CreateEpisode(1, 2);
        var finale = CreateEpisode(1, 3);
        var special = CreateSpecialAfterSeason(1);
        Play(first, _firstEpisodeDate);
        Play(second, _secondEpisodeDate);
        Play(finale, _finaleDate);
        Play(special, _finaleDate.AddDays(-1));

        SetBatch(new NextUpEpisodeBatchResult
        {
            LastWatched = finale,
            LastWatchedForRewatching = finale,
            Specials = [special]
        });

        var result = GetNextUp();

        Assert.Equal([special.Id], result.Items.Select(item => item.Id));
    }

    [Fact]
    public void GetNextUp_UnplayedSpecial_RewatchingStillOffersSpecial()
    {
        var first = CreateEpisode(1, 1);
        var second = CreateEpisode(1, 2);
        var finale = CreateEpisode(1, 3);
        var special = CreateSpecialAfterSeason(1);
        Play(first, _firstEpisodeDate);
        Play(second, _secondEpisodeDate);
        Play(finale, _finaleDate);

        SetBatch(new NextUpEpisodeBatchResult
        {
            LastWatched = finale,
            LastWatchedForRewatching = finale,
            Specials = [special]
        });

        var result = GetNextUp();

        Assert.Contains(result.Items, item => item.Id.Equals(special.Id));
    }

    private static (int Season, int Episode, int Position) AiredOrder(BaseItem item)
    {
        var episode = (Episode)item;

        if (episode.AirsAfterSeasonNumber is { } afterSeason)
        {
            return (afterSeason, int.MaxValue, 1);
        }

        if (episode.AirsBeforeSeasonNumber is { } beforeSeason)
        {
            return (beforeSeason, episode.AirsBeforeEpisodeNumber ?? 0, -1);
        }

        return (episode.ParentIndexNumber ?? 0, episode.IndexNumber ?? 0, 0);
    }

    private static Episode CreateEpisode(int season, int episodeNumber)
    {
        return new Episode
        {
            Id = Guid.NewGuid(),
            ParentIndexNumber = season,
            IndexNumber = episodeNumber
        };
    }

    private static Episode CreateSpecialAfterSeason(int season)
    {
        return new Episode
        {
            Id = Guid.NewGuid(),
            ParentIndexNumber = 0,
            IndexNumber = 1,
            AirsAfterSeasonNumber = season
        };
    }

    private static Episode CreateSpecialBeforeEpisode(int season, int episodeNumber)
    {
        return new Episode
        {
            Id = Guid.NewGuid(),
            ParentIndexNumber = 0,
            IndexNumber = 1,
            AirsBeforeSeasonNumber = season,
            AirsBeforeEpisodeNumber = episodeNumber
        };
    }

    private void Play(BaseItem item, DateTime playedDate)
    {
        _userData[item.Id] = new UserItemData
        {
            Key = item.Id.ToString("N"),
            Played = true,
            LastPlayedDate = playedDate
        };
    }

    private UserItemData GetUserData(BaseItem item)
    {
        return _userData.GetValueOrDefault(item.Id) ?? new UserItemData { Key = item.Id.ToString("N") };
    }

    private void SetBatch(NextUpEpisodeBatchResult result)
    {
        _libraryManager
            .Setup(m => m.GetNextUpEpisodesBatch(It.IsAny<InternalItemsQuery>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(new Dictionary<string, NextUpEpisodeBatchResult> { [SeriesKey] = result });
    }

    private QueryResult<BaseItem> GetNextUp()
    {
        var manager = new TVSeriesManager(_userDataManager.Object, _libraryManager.Object, _configurationManager.Object);
        var query = new NextUpQuery
        {
            User = _user,
            EnableRewatching = true,
            EnableResumable = true
        };

        return manager.GetNextUp(query, [], new DtoOptions());
    }
}
