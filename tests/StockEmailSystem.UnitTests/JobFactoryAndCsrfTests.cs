using FluentAssertions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.UserConfig.Contracts;
using StockEmailSystem.UserConfig.Security;
using StockEmailSystem.UserConfig.Services;

namespace StockEmailSystem.UnitTests;

public sealed class JobFactoryAndCsrfTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConfirmSaveJobAsync_AllowsKeepingExistingRetiredServiceButRejectsNewlyAddingRetiredService()
    {
        // Arrange
        var userUuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var retiredCatalog = new ServiceCatalogItem
        {
            Service = "OLD_TICKER",
            PublicCatalog = new PublicServiceCatalog { Service = "OLD_TICKER", DisplayName = "Old", IsActive = false },
            AllowedSources = [new ServiceAllowedSource { Service = "OLD_TICKER", DataSource = DataSourceIds.Databento }]
        };
        var activeCatalog = new ServiceCatalogItem
        {
            Service = "NVDA_TICKER",
            PublicCatalog = new PublicServiceCatalog { Service = "NVDA_TICKER", DisplayName = "NVDA", IsActive = true },
            AllowedSources = [new ServiceAllowedSource { Service = "NVDA_TICKER", DataSource = DataSourceIds.Databento }]
        };

        var serviceRepo = Substitute.For<IServiceCatalogRepository>();
        serviceRepo.GetAllWithAllowedSourcesAsync(Arg.Any<CancellationToken>())
            .Returns([retiredCatalog, activeCatalog]);

        var existingJobWithRetired = new UserJob
        {
            JobId = jobId,
            Uuid = userUuid,
            TriggerTimeStamp = "08:00",
            IsEnabled = true,
            SelectedServices = [new UserSelectedService { Uuid = userUuid, JobId = jobId, Service = "OLD_TICKER", DisplayOrder = 0 }]
        };

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetByUserAndJobIdAsync(userUuid, jobId, Arg.Any<CancellationToken>()).Returns(existingJobWithRetired);
        jobRepo.ReplaceJobSelectionsAtomicAsync(
                userUuid, jobId, "08:30", "Morning", true, Arg.Any<IReadOnlyList<JobServiceSelectionInput>>(), Arg.Any<CancellationToken>())
            .Returns(existingJobWithRetired);

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        var service = new JobFactoryService(jobRepo, serviceRepo, queueRepo, new FixedTimeProvider(NowUtc));

        // Act 1: Keeping already-saved retired service OLD_TICKER succeeds and cancels unsent queue
        var keepResult = await service.ConfirmSaveJobAsync(
            userUuid,
            jobId,
            new UpdateDigestJobRequest(
                "08:30",
                "Morning",
                true,
                [new DigestServiceSelectionInputDto("OLD_TICKER", 0, [DataSourceIds.Databento])]));

        keepResult.IsSuccess.Should().BeTrue();
        await queueRepo.Received(1).CancelUnsentForJobAsync(jobId, null, Arg.Any<CancellationToken>());

        // Act 2: Newly adding retired service on a job that did NOT already have it is rejected
        var jobWithoutRetiredId = Guid.NewGuid();
        jobRepo.GetByUserAndJobIdAsync(userUuid, jobWithoutRetiredId, Arg.Any<CancellationToken>())
            .Returns(new UserJob { JobId = jobWithoutRetiredId, Uuid = userUuid, TriggerTimeStamp = "08:00", IsEnabled = true });

        var addRetiredResult = await service.ConfirmSaveJobAsync(
            userUuid,
            jobWithoutRetiredId,
            new UpdateDigestJobRequest(
                "08:00",
                "Morning",
                true,
                [new DigestServiceSelectionInputDto("OLD_TICKER", 0, [DataSourceIds.Databento])]));

        addRetiredResult.IsSuccess.Should().BeFalse();
        addRetiredResult.ErrorKind.Should().Be(JobFactoryErrorKind.Validation);
        addRetiredResult.ErrorMessage.Should().Contain("retired");
    }

    [Fact]
    public async Task ConfirmSaveJobAsync_RejectsIllegalSourceAgainstNormalizedServiceAllowedSources()
    {
        // Arrange
        var userUuid = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var serviceRepo = Substitute.For<IServiceCatalogRepository>();
        serviceRepo.GetAllWithAllowedSourcesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ServiceCatalogItem
                {
                    Service = "TEST_MOCK",
                    PublicCatalog = new PublicServiceCatalog { Service = "TEST_MOCK", IsActive = true },
                    AllowedSources = [new ServiceAllowedSource { Service = "TEST_MOCK", DataSource = DataSourceIds.ArbitraryDataClient }]
                }
            ]);

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetByUserAndJobIdAsync(userUuid, jobId, Arg.Any<CancellationToken>())
            .Returns(new UserJob { JobId = jobId, Uuid = userUuid, TriggerTimeStamp = "08:00" });

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        var service = new JobFactoryService(jobRepo, serviceRepo, queueRepo, new FixedTimeProvider(NowUtc));

        // Act
        var result = await service.ConfirmSaveJobAsync(
            userUuid,
            jobId,
            new UpdateDigestJobRequest(
                "08:00",
                null,
                true,
                [new DigestServiceSelectionInputDto("TEST_MOCK", 0, [DataSourceIds.Databento])]));

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.ErrorKind.Should().Be(JobFactoryErrorKind.Validation);
        result.ErrorMessage.Should().Contain("not allowed");
        await jobRepo.DidNotReceive().ReplaceJobSelectionsAtomicAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<bool>(),
            Arg.Any<IReadOnlyList<JobServiceSelectionInput>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DualCsrfEndpointFilter_EnforcesBothCustomHeaderAndAntiforgeryOnMutatingRequests()
    {
        // Arrange
        var filter = new DualCsrfEndpointFilter();
        var antiforgery = Substitute.For<IAntiforgery>();
        var services = new ServiceCollection();
        services.AddSingleton(antiforgery);
        using var provider = services.BuildServiceProvider();

        // Case 1: Missing X-CSRF header -> 403
        var ctxMissingHeader = new DefaultHttpContext { RequestServices = provider };
        ctxMissingHeader.Request.Method = HttpMethods.Put;
        var res1 = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(ctxMissingHeader),
            _ => ValueTask.FromResult<object?>("OK"));

        res1.Should().BeOfType<ProblemHttpResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        // Case 2: Has X-CSRF: 1 but invalid antiforgery token -> 403
        antiforgery.ValidateRequestAsync(Arg.Any<HttpContext>())
            .Returns(_ => Task.FromException(new AntiforgeryValidationException("bad token")));

        var ctxBadToken = new DefaultHttpContext { RequestServices = provider };
        ctxBadToken.Request.Method = HttpMethods.Post;
        ctxBadToken.Request.Headers["X-CSRF"] = "1";
        var res2 = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(ctxBadToken),
            _ => ValueTask.FromResult<object?>("OK"));

        res2.Should().BeOfType<ProblemHttpResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        // Case 3: Has X-Requested-With: XMLHttpRequest AND valid antiforgery -> passes
        antiforgery.ValidateRequestAsync(Arg.Any<HttpContext>()).Returns(Task.CompletedTask);
        var ctxValid = new DefaultHttpContext { RequestServices = provider };
        ctxValid.Request.Method = HttpMethods.Delete;
        ctxValid.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
        var res3 = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(ctxValid),
            _ => ValueTask.FromResult<object?>("PASSED"));

        res3.Should().Be("PASSED");
    }

    [Fact]
    public void CsrfCookieService_EnforcesSecureByDefaultInProductionAndHonorsOptInHttpOverride()
    {
        // Arrange
        var antiforgery = Substitute.For<IAntiforgery>();
        antiforgery.GetAndStoreTokens(Arg.Any<HttpContext>())
            .Returns(new AntiforgeryTokenSet("req-token", "cookie-token", "form-field", "X-XSRF-TOKEN"));

        var prodEnv = Substitute.For<IHostEnvironment>();
        prodEnv.EnvironmentName.Returns(Environments.Production);

        // Case 1: Production default (flag omitted) -> Secure=true even on plain HTTP (fail-closed)
        var defaultConfig = new ConfigurationBuilder().Build();
        var defaultSvc = new CsrfCookieService(antiforgery, prodEnv, defaultConfig);
        var httpCtxDefault = new DefaultHttpContext();
        httpCtxDefault.Request.Scheme = "http";
        defaultSvc.WriteTokenCookie(httpCtxDefault);
        httpCtxDefault.Response.Headers.SetCookie.ToString().Should().Contain("XSRF-TOKEN=req-token");
        httpCtxDefault.Response.Headers.SetCookie.ToString().Should().Contain("secure");

        // Case 2: Production with explicit opt-in AllowInsecureHttpCookies=true on HTTP -> Secure=false
        var optInConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WebApi:AllowInsecureHttpCookies"] = "true"
            })
            .Build();
        var optInSvc = new CsrfCookieService(antiforgery, prodEnv, optInConfig);
        var httpCtxOptIn = new DefaultHttpContext();
        httpCtxOptIn.Request.Scheme = "http";
        optInSvc.WriteTokenCookie(httpCtxOptIn);
        httpCtxOptIn.Response.Headers.SetCookie.ToString().Should().Contain("XSRF-TOKEN=req-token");
        httpCtxOptIn.Response.Headers.SetCookie.ToString().Should().NotContain("secure");

        // Case 3: Production with AllowInsecureHttpCookies=true on HTTPS -> still Secure=true
        var httpsCtxOptIn = new DefaultHttpContext();
        httpsCtxOptIn.Request.Scheme = "https";
        optInSvc.WriteTokenCookie(httpsCtxOptIn);
        httpsCtxOptIn.Response.Headers.SetCookie.ToString().Should().Contain("secure");
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
