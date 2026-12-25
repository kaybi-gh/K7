using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportFilters;
using K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportsPage;
using K7.Server.Application.UnitTests.Features.Retrospectives;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;

namespace K7.Server.Application.UnitTests.Features.DiagnosticReports;

[TestFixture]
public class GetClientDiagnosticReportsPageTests
{
    private readonly Guid _tvId = Guid.NewGuid();

    private RetrospectiveTestBed _bed = null!;
    private AccountNameResolver _names = null!;
    private Guid _graceId;

    [SetUp]
    public void SetUp()
    {
        _bed = new RetrospectiveTestBed();
        _graceId = _bed.AddUser("grace");
        _names = new AccountNameResolver(_bed.Context, Substitute.For<IIdentityService>());
        _bed.Context.Devices.Add(new Device { ClientType = ClientType.Native, Id = _tvId, DeviceName = "Living room" });
        _bed.Context.Devices.Add(new Device { ClientType = ClientType.Native, Id = Guid.NewGuid(), DeviceName = "Never reported" });
        _bed.Context.ClientDiagnosticArchives.AddRange(
            Report(_bed.UserId, 1, "1.0.0", "Android", size: 30, deviceId: _tvId),
            Report(_graceId, 2, "1.1.0", "Android", size: 10),
            Report(_graceId, 3, "1.2.0", "Web", size: 20));
        _bed.Context.SaveChanges();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [TestCase(ClientDiagnosticReportsOrderingOption.CreatedDesc, "1.2.0,1.1.0,1.0.0")]
    [TestCase(ClientDiagnosticReportsOrderingOption.CreatedAsc, "1.0.0,1.1.0,1.2.0")]
    [TestCase(ClientDiagnosticReportsOrderingOption.SizeDesc, "1.0.0,1.2.0,1.1.0")]
    public async Task Handle_ShouldSort_WhenAsked(ClientDiagnosticReportsOrderingOption sort, string expected) =>
        (await VersionsAsync(new() { Sort = sort })).Should().Be(expected);

    [TestCase("GRA", "1.2.0,1.1.0")]
    [TestCase("living", "1.0.0")]
    [TestCase("1.1", "1.1.0")]
    [TestCase("web", "1.2.0")]
    [TestCase("nothing", "")]
    public async Task Handle_ShouldLookInTheSenderTheDeviceAndTheApp_WhenSearching(string search, string expected) =>
        (await VersionsAsync(new() { Search = search })).Should().Be(expected);

    [Test]
    public async Task Handle_ShouldKeepTheUserTheDeviceAndThePlatform_WhenFiltered()
    {
        (await VersionsAsync(new() { UserId = _graceId })).Should().Be("1.2.0,1.1.0");
        (await VersionsAsync(new() { DeviceId = _tvId })).Should().Be("1.0.0");
        (await VersionsAsync(new() { UserId = _graceId, Platform = "Android" })).Should().Be("1.1.0");
    }

    [Test]
    public async Task Handle_ShouldCountEverythingAndNameTheSender_WhenItReturnsOnePage()
    {
        var page = await Handler().Handle(new() { PageNumber = 2, PageSize = 2 }, CancellationToken.None);

        page.TotalCount.Should().Be(3);
        var report = page.Items.Should().ContainSingle().Subject;
        report.UserName.Should().Be("owner");
        report.DeviceName.Should().Be("Living room");
    }

    [Test]
    public async Task Filters_ShouldOnlyOfferWhatSentAReport()
    {
        var filters = await new GetClientDiagnosticReportFiltersQueryHandler(_bed.Context, _names)
            .Handle(new(), CancellationToken.None);

        filters.Users.Select(u => u.Name).Should().BeEquivalentTo("owner", "grace");
        filters.Devices.Should().ContainSingle().Which.Id.Should().Be(_tvId);
        filters.Platforms.Should().Equal("Android", "Web");
    }

    private ClientDiagnosticArchive Report(
        Guid userId, int day, string version, string platform, long size, Guid? deviceId = null) => new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeviceId = deviceId,
            CreatedAt = _bed.Time.GetUtcNow().AddDays(day),
            ClientVersion = version,
            Platform = platform,
            SizeBytes = size
        };

    private GetClientDiagnosticReportsPageQueryHandler Handler() => new(_bed.Context, _names);

    private async Task<string> VersionsAsync(GetClientDiagnosticReportsPageQuery query) =>
        string.Join(',', (await Handler().Handle(query, CancellationToken.None)).Items.Select(r => r.ClientVersion));
}
