using System.Net;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using K7.Shared.Services;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class DeviceListLoaderTests
{
    private static readonly Guid _aliceId = Guid.NewGuid();

    [Test]
    public async Task GetRange_ShouldReadOnlyThePagesOfTheRange_WhenServerFilters()
    {
        var devices = Devices(230);
        var api = Api(devices, filteredByServer: true);
        var loader = Loader(api, new GetDevicesQuery { Search = "x" });

        var range = await loader.GetRangeAsync(95, 10);

        range.Select(d => d.Id).Should().Equal(devices.Skip(95).Take(10).Select(d => d.Id));
        loader.TotalCount.Should().Be(230);
        loader.IndexOf(devices[97].Id.ToString("N")).Should().Be(97);
        loader.IndexOf(devices[220].Id.ToString("N")).Should().Be(-1);
        await api.Received(3).GetDevicesAsync(Arg.Any<GetDevicesQuery>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRange_ShouldStopAtTheEnd_WhenRangeGoesPastIt()
    {
        var loader = Loader(Api(Devices(60), filteredByServer: true), new GetDevicesQuery());

        (await loader.GetRangeAsync(55, 20)).Should().HaveCount(5);
    }

    [Test]
    public async Task GetRange_ShouldFilterHere_WhenServerIgnoresTheFilters()
    {
        var devices = Devices(230);
        devices[3] = devices[3] with { DeviceName = "Salon" };
        devices[205] = devices[205] with { Users = [new LiteUserDto { Id = _aliceId }], DeviceName = "Phone" };
        devices[206] = devices[206] with { DeviceName = ShareVisitorDevice.Name };
        var api = Api(devices, filteredByServer: false);

        (await Loader(api, new GetDevicesQuery { Search = "salon" }).GetRangeAsync(0, 10))
            .Select(d => d.Id).Should().Equal(devices[3].Id);
        (await Loader(api, new GetDevicesQuery { Search = "ali" }).GetRangeAsync(0, 10))
            .Select(d => d.Id).Should().Equal(devices[205].Id);
        (await Loader(api, new GetDevicesQuery { ExcludeShareVisitors = true }).GetAllAsync())
            .Should().HaveCount(229);
    }

    [Test]
    public async Task GetRange_ShouldTryAgain_WhenAPageFailed()
    {
        var api = Substitute.For<IDeviceApiService>();
        api.GetDevicesAsync(default!).ReturnsForAnyArgs(
            _ => throw new HttpRequestException(),
            _ => new PaginatedListDto<DeviceDto> { Items = Devices(1), TotalCount = 1, FilteredByServer = true });
        var loader = Loader(api, new GetDevicesQuery());

        await loader.Invoking(l => l.GetRangeAsync(0, 1)).Should().ThrowAsync<HttpRequestException>();
        (await loader.GetRangeAsync(0, 1)).Should().HaveCount(1);
    }

    [Test]
    public async Task DeleteDevices_ShouldGoOneByOne_WhenServerHasNoBulkRoute()
    {
        var handler = new OldServer();
        var service = new K7ServerService(new HttpClient(handler) { BaseAddress = new Uri("https://k7.test/") });

        var failed = await service.DeleteDevicesAsync([.. Enumerable.Range(0, 150).Select(_ => Guid.NewGuid())]);

        failed.Should().Be(0);
        handler.Bulk.Should().Be(1);
        handler.Single.Should().Be(150);
    }

    private static DeviceListLoader Loader(IDeviceApiService api, GetDevicesQuery query) =>
        new(api, query, () => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
            new Dictionary<Guid, string> { [_aliceId] = "Alice" }));

    private static IDeviceApiService Api(List<DeviceDto> devices, bool filteredByServer)
    {
        var api = Substitute.For<IDeviceApiService>();
        api.GetDevicesAsync(default!).ReturnsForAnyArgs(call =>
        {
            var query = call.Arg<GetDevicesQuery>();
            var size = query.PageSize;
            return new PaginatedListDto<DeviceDto>
            {
                Items = [.. devices.Skip((query.PageNumber - 1) * size).Take(size)],
                TotalCount = devices.Count,
                FilteredByServer = filteredByServer
            };
        });
        return api;
    }

    internal static List<DeviceDto> Devices(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new DeviceDto
        {
            Id = Guid.NewGuid(),
            DeviceName = $"Device {i}",
            ClientType = ClientType.Native,
            PlaybackCapabilities = new DevicePlaybackCapabilitiesDto { SupportedMediaFormats = [], SupportedSubtitlesCodecs = [] },
            Users = []
        })];

    private sealed class OldServer : HttpMessageHandler
    {
        public int Bulk { get; private set; }
        public int Single { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var bulk = request.Method == HttpMethod.Post;
            if (bulk)
                Bulk++;
            else
                Single++;
            return Task.FromResult(new HttpResponseMessage(bulk ? HttpStatusCode.MethodNotAllowed : HttpStatusCode.NoContent));
        }
    }
}
