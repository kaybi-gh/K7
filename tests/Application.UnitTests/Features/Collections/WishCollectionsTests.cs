using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Collections.Commands.AddCollectionItem;
using K7.Server.Application.Features.Collections.Commands.AddCollectionTitle;
using K7.Server.Application.Features.Collections.Commands.AddMediaWish;
using K7.Server.Application.Features.Collections.Commands.AddWish;
using K7.Server.Application.Features.Collections.Commands.CreateCollection;
using K7.Server.Application.Features.Collections.Commands.DeleteCollection;
using K7.Server.Application.Features.Collections.Commands.RemoveMediaWish;
using K7.Server.Application.Features.Collections.Commands.RemoveWish;
using K7.Server.Application.Features.Collections.Commands.SetCollectionHidden;
using K7.Server.Application.Features.Collections.Commands.SetDefaultWishCollection;
using K7.Server.Application.Features.Collections.Commands.UpdateCollection;
using K7.Server.Application.Features.Collections.Queries.GetCollectionItems;
using K7.Server.Application.Features.Collections.Queries.GetCollections;
using K7.Server.Application.Features.Collections.Queries.GetMediaWishLists;
using K7.Server.Application.Features.Collections.Queries.GetMediaWishState;
using K7.Server.Application.Features.Collections.Queries.GetWishes;
using K7.Server.Application.Features.Collections.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Restrictions;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Shared.Dtos.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.UnitTests.Features.Collections;

[TestFixture]
public class WishCollectionsTests
{
    private DiscoveryTestBed _bed = null!;
    private WishCollectionService _wishes = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _wishes = new WishCollectionService(_bed.Context, _bed.Access, _bed.ExternalCatalog, _bed.Time);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<Guid> AddWish(MediaType mediaType, string externalId) =>
        new AddWishCommandHandler(_bed.CurrentUser, _wishes).Handle(new AddWishCommand(mediaType, externalId), CancellationToken.None);

    private Task RemoveWish(MediaType mediaType, string externalId) =>
        new RemoveWishCommandHandler(_bed.Context, _bed.CurrentUser, _bed.ExternalCatalog)
            .Handle(new RemoveWishCommand(mediaType, externalId), CancellationToken.None);

    private Collection AddCollection(string title, CollectionKind kind, Guid? userId = null, MediaType? mediaType = null)
    {
        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Title = title,
            UserId = userId ?? _bed.UserId,
            Kind = kind,
            MediaType = mediaType
        };
        _bed.Context.Collections.Add(collection);
        return collection;
    }

    private Task<List<CollectionItem>> ItemsOf(Guid collectionId) =>
        _bed.Context.CollectionItems.AsNoTracking().Where(i => i.CollectionId == collectionId).OrderBy(i => i.Order).ToListAsync();

    [Test]
    public async Task AddWish_ShouldMakeTheDefaultWishCollection_AndKeepWhatTheProviderSaysOfTheTitle()
    {
        _bed.AddTitle(MediaType.Serie, "10", "Severance");

        var id = await AddWish(MediaType.Serie, "10");

        var collection = await _bed.Context.Collections.SingleAsync();
        collection.Kind.Should().Be(CollectionKind.Wishes);
        collection.IsDefault.Should().BeTrue();
        collection.Title.Should().Be(Collection.DefaultWishesTitle);
        collection.UserId.Should().Be(_bed.UserId);
        collection.VisibilityScope.Should().Be(VisibilityScope.Nobody);
        var item = await _bed.Context.CollectionItems.SingleAsync();
        item.Id.Should().Be(id);
        item.CollectionId.Should().Be(collection.Id);
        item.MediaId.Should().BeNull();
        item.ProviderName.Should().Be("tmdb");
        item.ExternalMediaType.Should().Be(MediaType.Serie);
        item.ExternalTitle.Should().Be("Severance");
        item.ExternalYear.Should().Be(2024);
        item.ExternalPosterUrl.Should().Be("https://img/10.jpg");
        item.AddedAt.Should().Be(_bed.Time.GetUtcNow());
        item.AnnouncedAt.Should().BeNull();
    }

    [Test]
    public async Task AddWish_ShouldChangeNothing_WhenTheTitleIsAlreadyWished()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var first = await AddWish(MediaType.Movie, "10");
        var second = await AddWish(MediaType.Movie, "10");

        second.Should().Be(first);
        (await _bed.Context.CollectionItems.CountAsync()).Should().Be(1);
        (await _bed.Context.Collections.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task AddWish_ShouldKeepAMovieAndAShowApart_WhenTheyShareANumber()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddTitle(MediaType.Serie, "10", "Dune: Prophecy");

        await AddWish(MediaType.Movie, "10");
        await AddWish(MediaType.Serie, "10");

        (await _bed.Context.CollectionItems.Select(i => i.Order).ToListAsync()).Should().BeEquivalentTo([0, 1]);
    }

    [Test]
    public async Task AddWish_ShouldPointAtTheMedia_WhenTheCatalogAlreadyHasTheTitle()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        await AddWish(MediaType.Movie, "10");

        var item = await _bed.Context.CollectionItems.SingleAsync();
        item.MediaId.Should().Be(mediaId);
        item.ExternalId.Should().Be("10");
        item.AnnouncedAt.Should().NotBeNull("a title already here is never announced as an arrival");
    }

    [Test]
    public async Task AddWish_ShouldWork_WhenDiscoveryAndRequestsAreOff()
    {
        _bed.Settings = new() { DiscoverEnabled = false, RequestsEnabled = false };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        await AddWish(MediaType.Movie, "10");

        (await _bed.Context.CollectionItems.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task AddWish_ShouldRefuse_WhenTheTitleIsAboveTheAgeOfTheViewer()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Horror", contentRating: "R");
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        await _bed.SaveAsync();

        var act = () => AddWish(MediaType.Movie, "10");

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task AddWish_ShouldRefuse_WhenTheAccountIsUnderARestrictionProfile()
    {
        var profile = new ContentRestrictionProfile
        {
            Id = Guid.NewGuid(),
            Name = "Kids",
            RuleFilter = new RuleGroup
            {
                MatchCondition = RuleMatchCondition.Any,
                Items = [new ConditionRuleItem { Field = "Genre", Operator = RuleOperator.Equals, Value = "Horror" }]
            }
        };
        _bed.Context.ContentRestrictionProfiles.Add(profile);
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.ContentRestrictionProfileId = profile.Id;
        await _bed.SaveAsync();
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => AddWish(MediaType.Movie, "10");

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task AddWish_ShouldThrowNotFound_WhenTheProviderDoesNotKnowTheTitle()
    {
        var act = () => AddWish(MediaType.Movie, "404");

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task AddWish_ShouldUseTheCollectionChosenAsDefault()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var first = _bed.DefaultWishesOf(_bed.UserId);
        first.IsDefault = false;
        var chosen = AddCollection("Films", CollectionKind.Wishes);
        chosen.IsDefault = true;
        await _bed.SaveAsync();

        await AddWish(MediaType.Movie, "10");

        (await ItemsOf(chosen.Id)).Should().ContainSingle();
        (await ItemsOf(first.Id)).Should().BeEmpty();
    }

    [Test]
    public async Task RemoveWish_ShouldOnlyTouchTheDefaultWishesOfTheAccount()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddWish(MediaType.Movie, "10");
        var theirs = _bed.AddWish(MediaType.Movie, "10", other);
        var elsewhere = AddCollection("Films", CollectionKind.Wishes);
        _bed.Context.CollectionItems.Add(new CollectionItem
        {
            Id = Guid.NewGuid(),
            CollectionId = elsewhere.Id,
            ProviderName = "tmdb",
            ExternalId = "10",
            ExternalMediaType = MediaType.Movie
        });
        await _bed.SaveAsync();

        await RemoveWish(MediaType.Movie, "10");

        var left = await _bed.Context.CollectionItems.AsNoTracking().ToListAsync();
        left.Select(i => i.CollectionId).Should().BeEquivalentTo([theirs.CollectionId, elsewhere.Id]);
    }

    [Test]
    public async Task RemoveWish_ShouldAlsoRemoveTheMediaOfTheTitle_WhenItWasWishedFromTheCatalog()
    {
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        var collection = _bed.DefaultWishesOf(_bed.UserId);
        _bed.Context.CollectionItems.Add(new CollectionItem { Id = Guid.NewGuid(), CollectionId = collection.Id, MediaId = mediaId });
        await _bed.SaveAsync();

        await RemoveWish(MediaType.Movie, "10");

        (await _bed.Context.CollectionItems.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task RemoveWish_ShouldDoNothing_WhenTheTitleIsNotWished()
    {
        var act = () => RemoveWish(MediaType.Movie, "10");

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task MediaWish_ShouldAddReadAndRemoveAMediaOfTheCatalog()
    {
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();
        var state = new GetMediaWishStateQueryHandler(_bed.Context, _bed.CurrentUser);

        (await state.Handle(new GetMediaWishStateQuery(mediaId), CancellationToken.None)).Should().BeFalse();

        var first = await new AddMediaWishCommandHandler(_bed.CurrentUser, _wishes).Handle(new AddMediaWishCommand(mediaId), CancellationToken.None);
        var second = await new AddMediaWishCommandHandler(_bed.CurrentUser, _wishes).Handle(new AddMediaWishCommand(mediaId), CancellationToken.None);

        second.Should().Be(first);
        (await state.Handle(new GetMediaWishStateQuery(mediaId), CancellationToken.None)).Should().BeTrue();
        var item = await _bed.Context.CollectionItems.AsNoTracking().SingleAsync();
        item.MediaId.Should().Be(mediaId);
        item.AddedAt.Should().Be(_bed.Time.GetUtcNow());

        await new RemoveMediaWishCommandHandler(_bed.Context, _bed.CurrentUser).Handle(new RemoveMediaWishCommand(mediaId), CancellationToken.None);

        (await state.Handle(new GetMediaWishStateQuery(mediaId), CancellationToken.None)).Should().BeFalse();
        (await _bed.Context.Collections.CountAsync()).Should().Be(1, "the default wish collection stays");
    }

    [Test]
    public async Task MediaWishLists_ShouldStartWithTheDefault_AndSayWhichListsHoldTheMedia()
    {
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        var main = AddCollection("Main", CollectionKind.Wishes);
        main.IsDefault = true;
        var christmas = AddCollection("Christmas", CollectionKind.Wishes, mediaType: MediaType.Movie);
        AddCollection("Series", CollectionKind.Wishes, mediaType: MediaType.Serie);
        AddCollection("Classics", CollectionKind.Standard);
        AddCollection("Hidden", CollectionKind.Wishes).IsHidden = true;
        var item = new CollectionItem { Id = Guid.NewGuid(), CollectionId = christmas.Id, MediaId = mediaId };
        _bed.Context.CollectionItems.Add(item);
        await _bed.SaveAsync();

        var lists = await new GetMediaWishListsQueryHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new GetMediaWishListsQuery(mediaId), CancellationToken.None);

        lists.Select(l => (l.Id, l.ItemId)).Should().Equal((main.Id, null), (christmas.Id, item.Id));
    }

    [Test]
    public async Task MediaWishLists_ShouldOfferADefaultToMake_WhenTheAccountHasNone()
    {
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var lists = await new GetMediaWishListsQueryHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new GetMediaWishListsQuery(mediaId), CancellationToken.None);

        var only = lists.Should().ContainSingle().Subject;
        only.Id.Should().BeNull();
        only.IsDefault.Should().BeTrue();
        only.Title.Should().Be(Collection.DefaultWishesTitle);
        (await _bed.Context.Collections.CountAsync()).Should().Be(0, "reading makes nothing");
    }

    [Test]
    public async Task MediaWishState_ShouldBeFalse_WhenNobodyIsSignedIn()
    {
        _bed.CurrentUser.Id.Returns((Guid?)null);

        var wished = await new GetMediaWishStateQueryHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new GetMediaWishStateQuery(Guid.NewGuid()), CancellationToken.None);

        wished.Should().BeFalse();
    }

    [Test]
    public async Task GetWishes_ShouldMakeTheDefaultOnce()
    {
        var handler = new GetWishesQueryHandler(_bed.CurrentUser, _wishes);

        var first = await handler.Handle(new GetWishesQuery(), CancellationToken.None);
        var second = await handler.Handle(new GetWishesQuery(), CancellationToken.None);

        second.CollectionId.Should().Be(first.CollectionId);
        first.Title.Should().Be(Collection.DefaultWishesTitle);
        first.IsHidden.Should().BeFalse();
        (await _bed.Context.Collections.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task DefaultWishCollection_ShouldFindTheOneAlreadyMade()
    {
        var made = await DefaultWishCollection.GetOrCreateAsync(_bed.Context, _bed.UserId);

        var again = await DefaultWishCollection.GetOrCreateAsync(_bed.Context, _bed.UserId);

        again.Id.Should().Be(made.Id);
        (await DefaultWishCollection.FindAsync(_bed.Context, _bed.Catalog.AddOtherUser())).Should().BeNull();
    }

    [Test]
    public async Task AddCollectionTitle_ShouldAddToAnotherWishCollection()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var films = AddCollection("Films", CollectionKind.Wishes, mediaType: MediaType.Movie);
        await _bed.SaveAsync();

        await new AddCollectionTitleCommandHandler(_bed.Context, _bed.CurrentUser, _wishes)
            .Handle(new AddCollectionTitleCommand(films.Id, MediaType.Movie, "10"), CancellationToken.None);

        (await ItemsOf(films.Id)).Should().ContainSingle().Which.ExternalTitle.Should().Be("Dune");
    }

    [Test]
    public async Task AddCollectionTitle_ShouldRefuseAStandardCollection()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var standard = AddCollection("Classics", CollectionKind.Standard);
        await _bed.SaveAsync();

        var act = () => new AddCollectionTitleCommandHandler(_bed.Context, _bed.CurrentUser, _wishes)
            .Handle(new AddCollectionTitleCommand(standard.Id, MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Test]
    public async Task AddCollectionTitle_ShouldRefuseATitleOfAnotherType()
    {
        _bed.AddTitle(MediaType.Serie, "10", "Severance");
        var films = AddCollection("Films", CollectionKind.Wishes, mediaType: MediaType.Movie);
        await _bed.SaveAsync();

        var act = () => new AddCollectionTitleCommandHandler(_bed.Context, _bed.CurrentUser, _wishes)
            .Handle(new AddCollectionTitleCommand(films.Id, MediaType.Serie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Test]
    public async Task AddCollectionTitle_ShouldThrowNotFound_ForTheCollectionOfAnotherAccount()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var theirs = AddCollection("Theirs", CollectionKind.Wishes, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => new AddCollectionTitleCommandHandler(_bed.Context, _bed.CurrentUser, _wishes)
            .Handle(new AddCollectionTitleCommand(theirs.Id, MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task AddCollectionItem_ShouldChangeNothing_WhenTheMediaIsAlreadyInTheCollection()
    {
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        var classics = AddCollection("Classics", CollectionKind.Standard);
        await _bed.SaveAsync();
        var handler = new AddCollectionItemCommandHandler(_bed.Context, _bed.CurrentUser);

        var first = await handler.Handle(new AddCollectionItemCommand { CollectionId = classics.Id, MediaId = mediaId }, CancellationToken.None);
        var second = await handler.Handle(new AddCollectionItemCommand { CollectionId = classics.Id, MediaId = mediaId }, CancellationToken.None);

        second.Should().Be(first);
        (await ItemsOf(classics.Id)).Should().ContainSingle();
    }

    [Test]
    public async Task SetDefault_ShouldMoveTheDefault_AndShowTheNewOne()
    {
        var former = _bed.DefaultWishesOf(_bed.UserId);
        var chosen = AddCollection("Films", CollectionKind.Wishes);
        chosen.IsHidden = true;
        await _bed.SaveAsync();

        await new SetDefaultWishCollectionCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new SetDefaultWishCollectionCommand(chosen.Id), CancellationToken.None);

        var collections = await _bed.Context.Collections.AsNoTracking().ToDictionaryAsync(c => c.Id);
        collections[former.Id].IsDefault.Should().BeFalse();
        collections[chosen.Id].IsDefault.Should().BeTrue();
        collections[chosen.Id].IsHidden.Should().BeFalse();
    }

    [Test]
    public async Task SetDefault_ShouldRefuseAStandardCollection()
    {
        var standard = AddCollection("Classics", CollectionKind.Standard);
        await _bed.SaveAsync();

        var act = () => new SetDefaultWishCollectionCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new SetDefaultWishCollectionCommand(standard.Id), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Test]
    public async Task SetDefault_ShouldThrowNotFound_ForTheCollectionOfAnotherAccount()
    {
        var theirs = AddCollection("Theirs", CollectionKind.Wishes, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var act = () => new SetDefaultWishCollectionCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new SetDefaultWishCollectionCommand(theirs.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task SetHidden_ShouldHideAndShowTheCollection()
    {
        var wishes = _bed.DefaultWishesOf(_bed.UserId);
        await _bed.SaveAsync();
        var handler = new SetCollectionHiddenCommandHandler(_bed.Context, _bed.CurrentUser);

        await handler.Handle(new SetCollectionHiddenCommand(wishes.Id, true), CancellationToken.None);
        (await _bed.Context.Collections.AsNoTracking().SingleAsync()).IsHidden.Should().BeTrue();

        await handler.Handle(new SetCollectionHiddenCommand(wishes.Id, false), CancellationToken.None);
        (await _bed.Context.Collections.AsNoTracking().SingleAsync()).IsHidden.Should().BeFalse();
    }

    [Test]
    public async Task Delete_ShouldRefuseTheDefaultWishCollection_ButNotAnotherOne()
    {
        var wishes = _bed.DefaultWishesOf(_bed.UserId);
        var films = AddCollection("Films", CollectionKind.Wishes);
        await _bed.SaveAsync();
        var handler = new DeleteCollectionCommandHandler(_bed.Context, _bed.CurrentUser);

        var act = () => handler.Handle(new DeleteCollectionCommand(wishes.Id), CancellationToken.None);
        await act.Should().ThrowAsync<ValidationException>();

        await handler.Handle(new DeleteCollectionCommand(films.Id), CancellationToken.None);
        (await _bed.Context.Collections.AsNoTracking().Select(c => c.Id).ToListAsync()).Should().Equal(wishes.Id);
    }

    [Test]
    public async Task Create_ShouldKeepTheKind()
    {
        var id = await new CreateCollectionCommandHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new CreateCollectionCommand { Title = "Films", Kind = CollectionKind.Wishes, MediaType = MediaType.Movie }, CancellationToken.None);

        var collection = await _bed.Context.Collections.AsNoTracking().SingleAsync(c => c.Id == id);
        collection.Kind.Should().Be(CollectionKind.Wishes);
        collection.IsDefault.Should().BeFalse();
    }

    [Test]
    public void CreateValidator_ShouldKeepAWishCollectionPrivateAndManual()
    {
        var validator = new CreateCollectionCommandValidator();

        validator.Validate(new CreateCollectionCommand { Title = "Films", Kind = CollectionKind.Wishes }).IsValid.Should().BeTrue();
        validator.Validate(new CreateCollectionCommand { Title = "Films", Kind = CollectionKind.Wishes, IsPublic = true }).IsValid.Should().BeFalse();
        validator.Validate(new CreateCollectionCommand { Title = "Films", Kind = CollectionKind.Wishes, VisibilityScope = VisibilityScope.LocalServer }).IsValid.Should().BeFalse();
        validator.Validate(new CreateCollectionCommand
        {
            Title = "Films",
            Kind = CollectionKind.Wishes,
            MediaType = MediaType.Movie,
            RuleFilter = new RuleGroupDto { MatchCondition = RuleMatchCondition.All, Items = [] }
        }).IsValid.Should().BeFalse();
        validator.Validate(new CreateCollectionCommand { Title = "Films", Kind = (CollectionKind)42 }).IsValid.Should().BeFalse();
    }

    [Test]
    public async Task Update_ShouldKeepAWishCollectionPrivateAndManual()
    {
        var wishes = _bed.DefaultWishesOf(_bed.UserId);
        await _bed.SaveAsync();
        var handler = new UpdateCollectionCommandHandler(_bed.Context, _bed.CurrentUser);

        var shared = () => handler.Handle(new UpdateCollectionCommand { Id = wishes.Id, Title = "Mine", IsPublic = true }, CancellationToken.None);
        var dynamic = () => handler.Handle(new UpdateCollectionCommand
        {
            Id = wishes.Id,
            Title = "Mine",
            RuleFilter = new RuleGroupDto { MatchCondition = RuleMatchCondition.All, Items = [] }
        }, CancellationToken.None);

        await shared.Should().ThrowAsync<ValidationException>();
        await dynamic.Should().ThrowAsync<ValidationException>();

        await handler.Handle(new UpdateCollectionCommand { Id = wishes.Id, Title = "Mine" }, CancellationToken.None);
        (await _bed.Context.Collections.AsNoTracking().SingleAsync()).Title.Should().Be("Mine");
    }

    [Test]
    public async Task GetCollections_ShouldMakeTheDefault_AndFilterOnKindAndHidden()
    {
        var films = AddCollection("Films", CollectionKind.Wishes, mediaType: MediaType.Movie);
        films.IsHidden = true;
        AddCollection("Classics", CollectionKind.Standard);
        await _bed.SaveAsync();
        var handler = new GetCollectionsWithPaginationQueryHandler(_bed.Context, _bed.CurrentUser);

        var all = await handler.Handle(new GetCollectionsWithPaginationQuery { PageNumber = 1, PageSize = 20 }, CancellationToken.None);
        var wishes = await handler.Handle(new GetCollectionsWithPaginationQuery { PageNumber = 1, PageSize = 20, Kind = CollectionKind.Wishes, IncludeHidden = true }, CancellationToken.None);

        all.Items.Select(c => c.Title).Should().BeEquivalentTo([Collection.DefaultWishesTitle, "Classics"]);
        wishes.Items.Select(c => c.Title).Should().BeEquivalentTo([Collection.DefaultWishesTitle, "Films"]);
    }

    [Test]
    public async Task GetCollections_ShouldNotMakeADefault_ForAGuest()
    {
        _bed.SetRole(K7.Server.Domain.Constants.Roles.Guest);

        await new GetCollectionsWithPaginationQueryHandler(_bed.Context, _bed.CurrentUser)
            .Handle(new GetCollectionsWithPaginationQuery { PageNumber = 1, PageSize = 20 }, CancellationToken.None);

        (await _bed.Context.Collections.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task GetCollectionItems_ShouldMixTitlesWithMedias_ForTheOwnerOnly()
    {
        var mediaId = _bed.AddCatalogMovie("Here", "9");
        var collection = _bed.DefaultWishesOf(_bed.UserId);
        collection.IsPublic = true;
        _bed.Context.CollectionItems.Add(new CollectionItem { Id = Guid.NewGuid(), CollectionId = collection.Id, MediaId = mediaId, Order = 0 });
        var title = _bed.AddWish(MediaType.Movie, "10");
        title.Order = 1;
        await _bed.SaveAsync();
        var handler = new GetCollectionItemsWithPaginationQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States);
        var query = new GetCollectionItemsWithPaginationQuery { CollectionId = collection.Id, PageNumber = 1, PageSize = 20, IncludeUnavailable = true };

        var own = await handler.Handle(query, CancellationToken.None);

        own.Items.Should().HaveCount(2);
        own.GetExternalTitle(own.Items.Single(i => i.MediaId == mediaId)).Should().BeNull();
        var external = own.GetExternalTitle(own.Items.Single(i => i.MediaId is null));
        external.Should().NotBeNull();
        external!.ExternalId.Should().Be("10");
        external.Title.Should().Be("Title 10");
        external.InWishes.Should().BeTrue();

        var other = _bed.Catalog.AddOtherUser();
        await _bed.SaveAsync();
        _bed.SignInAs(other);
        var theirs = await handler.Handle(query, CancellationToken.None);

        theirs.Items.Should().ContainSingle().Which.MediaId.Should().Be(mediaId);
    }

    [Test]
    public async Task Arrival_ShouldTurnTheEntryIntoTheMedia_AndTellEachAccountOnce()
    {
        var published = Substitute.For<IDomainEventPublisher>();
        var arrivals = new WishArrivalService(_bed.Context, published, _bed.Time, NullLogger<WishArrivalService>.Instance);
        var other = _bed.Catalog.AddOtherUser();
        var mine = _bed.AddWish(MediaType.Movie, "10");
        var theirs = _bed.AddWish(MediaType.Movie, "10", other);
        var awaited = _bed.AddWish(MediaType.Movie, "11");
        _bed.AddWish(MediaType.Serie, "10");
        await _bed.SaveAsync();
        var before = await arrivals.CheckAsync();

        var duneId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();
        var first = await arrivals.CheckAsync();
        var second = await arrivals.CheckAsync();

        before.Should().Be(0);
        first.Should().Be(2);
        second.Should().Be(0);
        await published.Received(2).PublishAsync(Arg.Any<K7.Server.Domain.Events.WishTitleAvailableEvent>(), Arg.Any<CancellationToken>());
        await published.Received(1).PublishAsync(
            Arg.Is<K7.Server.Domain.Events.WishTitleAvailableEvent>(e => e.UserName == "viewer" && e.MediaTitle == "Title 10" && e.MediaType == MediaType.Movie),
            Arg.Any<CancellationToken>());
        mine.MediaId.Should().Be(duneId);
        mine.ExternalId.Should().Be("10", "the entry keeps the title it was wished as");
        mine.AnnouncedAt.Should().Be(_bed.Time.GetUtcNow());
        theirs.MediaId.Should().Be(duneId);
        awaited.MediaId.Should().BeNull();
        awaited.AnnouncedAt.Should().BeNull();
    }

    [Test]
    public async Task Arrival_ShouldTellOnce_WhenTheTitleIsWishedInTwoCollections_AndDropTheEntryAlreadyThere()
    {
        var published = Substitute.For<IDomainEventPublisher>();
        var arrivals = new WishArrivalService(_bed.Context, published, _bed.Time, NullLogger<WishArrivalService>.Instance);
        var duneId = _bed.AddCatalogMovie("Dune", "10");
        var inDefault = _bed.AddWish(MediaType.Movie, "10");
        var films = AddCollection("Films", CollectionKind.Wishes);
        _bed.Context.CollectionItems.Add(new CollectionItem
        {
            Id = Guid.NewGuid(),
            CollectionId = films.Id,
            ProviderName = "tmdb",
            ExternalId = "10",
            ExternalMediaType = MediaType.Movie,
            Order = 0
        });
        // The default collection also holds the media itself, wished from its page.
        _bed.Context.CollectionItems.Add(new CollectionItem { Id = Guid.NewGuid(), CollectionId = inDefault.CollectionId, MediaId = duneId, Order = 5 });
        await _bed.SaveAsync();

        await arrivals.CheckAsync();

        await published.Received(1).PublishAsync(Arg.Any<K7.Server.Domain.Events.WishTitleAvailableEvent>(), Arg.Any<CancellationToken>());
        (await ItemsOf(inDefault.CollectionId)).Should().ContainSingle().Which.MediaId.Should().Be(duneId);
        (await ItemsOf(films.Id)).Should().ContainSingle().Which.MediaId.Should().Be(duneId);
    }

    [Test]
    public async Task Arrival_ShouldRememberTheArrival_EvenWhenARuleCannotBeTold()
    {
        var published = Substitute.For<IDomainEventPublisher>();
        published.PublishAsync(Arg.Any<K7.Server.Domain.Events.WishTitleAvailableEvent>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("rule down"));
        var arrivals = new WishArrivalService(_bed.Context, published, _bed.Time, NullLogger<WishArrivalService>.Instance);
        var item = _bed.AddWish(MediaType.Movie, "10");
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        await arrivals.CheckAsync();
        var again = await arrivals.CheckAsync();

        again.Should().Be(0);
        item.AnnouncedAt.Should().NotBeNull();
    }

    [Test]
    public async Task Arrival_ShouldOnlyCheckTheRefreshedTitle_WhenAskedForOne()
    {
        var published = Substitute.For<IDomainEventPublisher>();
        var arrivals = new WishArrivalService(_bed.Context, published, _bed.Time, NullLogger<WishArrivalService>.Instance);
        var mine = _bed.AddWish(MediaType.Movie, "10");
        var other = _bed.AddWish(MediaType.Movie, "11");
        var duneId = _bed.AddCatalogMovie("Dune", "10");
        _bed.AddCatalogMovie("Other", "11");
        await _bed.SaveAsync();
        var dune = await _bed.Context.Medias.Include(m => m.ExternalIds).SingleAsync(m => m.Id == duneId);

        var first = await arrivals.CheckAsync(dune);
        var second = await arrivals.CheckAsync(dune);

        first.Should().Be(1);
        second.Should().Be(0);
        mine.MediaId.Should().Be(duneId);
        other.MediaId.Should().BeNull("the check of one title leaves the others to the check of the whole catalog");
    }

    [TestCase(MediaType.MusicTrack, "10", false)]
    [TestCase(MediaType.Movie, "", false)]
    [TestCase(MediaType.Movie, "10", true)]
    [TestCase(MediaType.Serie, "10", true)]
    [TestCase(MediaType.MusicAlbum, "10", true)]
    [TestCase(MediaType.MusicArtist, "10", true)]
    public void Validators_ShouldOnlyTakeATitleThatCanBeWishedWithAnIdentifier(MediaType mediaType, string externalId, bool expected)
    {
        new AddWishCommandValidator().Validate(new AddWishCommand(mediaType, externalId)).IsValid.Should().Be(expected);
        new AddCollectionTitleCommandValidator().Validate(new AddCollectionTitleCommand(Guid.NewGuid(), mediaType, externalId)).IsValid.Should().Be(expected);
    }

    [Test]
    public void Validators_ShouldRefuseAnIdentifierTooLongOrMissing()
    {
        new AddWishCommandValidator().Validate(new AddWishCommand(MediaType.Movie, new string('1', 65))).IsValid.Should().BeFalse();
        // Removing stays open to any type: it only drops what is there.
        new RemoveWishCommandValidator().Validate(new RemoveWishCommand(MediaType.MusicTrack, "10")).IsValid.Should().BeTrue();
        new RemoveWishCommandValidator().Validate(new RemoveWishCommand(MediaType.Movie, "")).IsValid.Should().BeFalse();
        new AddCollectionTitleCommandValidator().Validate(new AddCollectionTitleCommand(Guid.Empty, MediaType.Movie, "10")).IsValid.Should().BeFalse();
        new AddMediaWishCommandValidator().Validate(new AddMediaWishCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new AddMediaWishCommandValidator().Validate(new AddMediaWishCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
        new RemoveMediaWishCommandValidator().Validate(new RemoveMediaWishCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new SetDefaultWishCollectionCommandValidator().Validate(new SetDefaultWishCollectionCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new SetCollectionHiddenCommandValidator().Validate(new SetCollectionHiddenCommand(Guid.Empty, true)).IsValid.Should().BeFalse();
        new SetCollectionHiddenCommandValidator().Validate(new SetCollectionHiddenCommand(Guid.NewGuid(), true)).IsValid.Should().BeTrue();
    }

    [TestCase(MediaType.Movie, true)]
    [TestCase(MediaType.Serie, true)]
    [TestCase(MediaType.MusicAlbum, true)]
    [TestCase(MediaType.MusicArtist, true)]
    [TestCase(MediaType.MusicTrack, false)]
    [TestCase(MediaType.SerieEpisode, false)]
    public void IsWishable_ShouldOnlyTakeWhatAProviderCanName(MediaType mediaType, bool expected) =>
        WishCollectionService.IsWishable(mediaType).Should().Be(expected);
}
