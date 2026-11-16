using FluentAssertions;
using NSubstitute;
using StockEmailSystem.DBAccessor.Contracts;
using StockEmailSystem.DBAccessor.Services;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.UnitTests;

public sealed class DbAccessorServiceTests
{
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IUserJobRepository _userJobRepository = Substitute.For<IUserJobRepository>();
    private readonly IServiceCatalogRepository _serviceCatalogRepository = Substitute.For<IServiceCatalogRepository>();
    private readonly IDataSourceRepository _dataSourceRepository = Substitute.For<IDataSourceRepository>();
    private readonly DbAccessorService _sut;

    public DbAccessorServiceTests()
    {
        _sut = new DbAccessorService(
            _userRepository,
            _userJobRepository,
            _serviceCatalogRepository,
            _dataSourceRepository);
    }

    [Fact]
    public async Task CreateUserAsync_WhenValid_AssignsUuidAndPersistsUser()
    {
        // Arrange
        _userRepository
            .AddAsync(Arg.Any<User>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.Arg<User>());

        var request = new CreateUserRequest("  Tyler  ", "  tyler.s.kelly1010@gmail.com  ");

        // Act
        var result = await _sut.CreateUserAsync(request);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Uuid.Should().NotBe(Guid.Empty);
        result.Value.UserName.Should().Be("Tyler");
        result.Value.Email.Should().Be("tyler.s.kelly1010@gmail.com");
    }

    [Fact]
    public async Task CreateUserJobAsync_WhenTimeSlotNotThirtyMinuteIncrement_ReturnsFailure()
    {
        // Arrange
        var uuid = Guid.NewGuid();
        _userRepository.GetByUuidAsync(uuid, Arg.Any<CancellationToken>())
            .Returns(new User { Uuid = uuid, UserName = "Tyler", Email = "tyler@example.com" });

        // Act
        var result = await _sut.CreateUserJobAsync(uuid, new CreateUserJobRequest("08:15"));

        // Assert
        result.IsFailure.Should().BeTrue();
        await _userJobRepository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AddSelectedSourceAsync_WhenSourceIsIllegalForService_ReturnsFailure()
    {
        // Arrange
        var uuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        _userJobRepository.GetSelectedServiceAsync(uuid, jobId, "TEST_MOCK", Arg.Any<CancellationToken>())
            .Returns(new UserSelectedService { Uuid = uuid, JobId = jobId, Service = "TEST_MOCK" });

        _dataSourceRepository.GetByNameAsync(DataSourceIds.Databento, Arg.Any<CancellationToken>())
            .Returns(new DataSourceInfo { DataSource = DataSourceIds.Databento, CostPerRequest = null });

        _serviceCatalogRepository.GetByNameAsync("TEST_MOCK", Arg.Any<CancellationToken>())
            .Returns(new ServiceCatalogItem
            {
                Service = "TEST_MOCK",
                AcceptsDatabento = false,
                AcceptsApifySentiment = false,
                AcceptsArbitraryDataClient = true
            });

        // Act
        var result = await _sut.AddSelectedSourceAsync(
            uuid,
            jobId,
            "TEST_MOCK",
            new AddSelectedSourceRequest(DataSourceIds.Databento));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("not legal");
        await _userJobRepository.DidNotReceiveWithAnyArgs().AddSelectedSourceAsync(default!, default);
    }

    [Fact]
    public async Task AddSelectedSourceAsync_WhenSourceIsLegal_PersistsSelectedSource()
    {
        // Arrange
        var uuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        _userJobRepository.GetSelectedServiceAsync(uuid, jobId, "NVDA_TICKER", Arg.Any<CancellationToken>())
            .Returns(new UserSelectedService { Uuid = uuid, JobId = jobId, Service = "NVDA_TICKER" });

        _dataSourceRepository.GetByNameAsync(DataSourceIds.Databento, Arg.Any<CancellationToken>())
            .Returns(new DataSourceInfo { DataSource = DataSourceIds.Databento, CostPerRequest = null });

        _serviceCatalogRepository.GetByNameAsync("NVDA_TICKER", Arg.Any<CancellationToken>())
            .Returns(new ServiceCatalogItem
            {
                Service = "NVDA_TICKER",
                AcceptsDatabento = true,
                AcceptsApifySentiment = true,
                AcceptsArbitraryDataClient = true
            });

        _userJobRepository.AddSelectedSourceAsync(Arg.Any<UserSelectedSource>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.Arg<UserSelectedSource>());

        // Act
        var result = await _sut.AddSelectedSourceAsync(
            uuid,
            jobId,
            "NVDA_TICKER",
            new AddSelectedSourceRequest("databento"));

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.DataSource.Should().Be(DataSourceIds.Databento);
    }
}
