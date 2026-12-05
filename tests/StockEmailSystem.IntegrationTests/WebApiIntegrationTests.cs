using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.IntegrationTests.Fixtures;
using StockEmailSystem.UserConfig.Contracts;

namespace StockEmailSystem.IntegrationTests;

[Collection(PostgresIntegrationCollection.Name)]
public sealed class WebApiIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly PostgresContainerFixture _dbFixture;
    private readonly StockEmailWebApiFactory _factory;

    public WebApiIntegrationTests(PostgresContainerFixture dbFixture)
    {
        _dbFixture = dbFixture;
        _factory = new StockEmailWebApiFactory(dbFixture.ConnectionString);
    }

    [Fact]
    public async Task AuthMe_WhenUnauthenticated_Returns401JsonWithout302Redirect()
    {
        using var client = CreateClientNoRedirects();

        var response = await client.GetAsync("/api/auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.Location.Should().BeNull();
        response.Content.Headers.ContentType?.MediaType.Should().Contain("json");
    }

    [Fact]
    public async Task AuthLifecycle_RegisterMeLogoutLogin_SetsHttpOnlyCookieAndRotatesXsrfToken()
    {
        using var client = CreateClientNoRedirects();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"alice_{suffix}@example.com";
        var userName = $"Alice_{suffix}";
        const string password = "Password123!";

        // 1. Fetch initial anonymous CSRF token
        var csrfRes = await client.GetAsync("/api/auth/csrf");
        csrfRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var anonXsrf = ExtractCookieValue(csrfRes, "XSRF-TOKEN");
        anonXsrf.Should().NotBeNullOrWhiteSpace();

        // 2. Register with Dual CSRF headers
        using var registerReq = CreateMutatingJsonRequest(
            HttpMethod.Post,
            "/api/auth/register",
            new RegisterRequest(userName, email, password),
            anonXsrf);

        var registerRes = await client.SendAsync(registerReq);
        registerRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var setCookies = registerRes.Headers.GetValues("Set-Cookie").ToList();
        setCookies.Should().Contain(c =>
            c.Contains(".StockEmailSystem.Auth=", StringComparison.Ordinal) &&
            c.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        var postRegisterXsrf = ExtractCookieValue(registerRes, "XSRF-TOKEN");
        postRegisterXsrf.Should().NotBeNullOrWhiteSpace();
        postRegisterXsrf.Should().NotBe(anonXsrf, "XSRF-TOKEN must rotate after register sign-in");

        var registeredUser = await registerRes.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
        registeredUser.Should().NotBeNull();
        registeredUser!.UserName.Should().Be(userName);
        registeredUser.Email.Should().Be(email);
        registeredUser.SubscriptionPlan.Should().Be("Free");

        // 3. GET /api/auth/me hydrates user cleanly
        var meRes = await client.GetAsync("/api/auth/me");
        meRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var meUser = await meRes.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
        meUser!.Uuid.Should().Be(registeredUser.Uuid);

        var activeXsrf = ExtractCookieValue(meRes, "XSRF-TOKEN") ?? postRegisterXsrf;

        // 4. Logout rotates XSRF-TOKEN back to anonymous principal
        using var logoutReq = CreateMutatingJsonRequest(HttpMethod.Post, "/api/auth/logout", payload: null, activeXsrf);
        var logoutRes = await client.SendAsync(logoutReq);
        logoutRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var postLogoutXsrf = ExtractCookieValue(logoutRes, "XSRF-TOKEN");
        postLogoutXsrf.Should().NotBeNullOrWhiteSpace();
        postLogoutXsrf.Should().NotBe(activeXsrf, "XSRF-TOKEN must rotate after logout");

        // /api/auth/me must now return 401
        var afterLogoutMe = await client.GetAsync("/api/auth/me");
        afterLogoutMe.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 5. Login with rotated anonymous token succeeds and rotates again
        using var loginReq = CreateMutatingJsonRequest(
            HttpMethod.Post,
            "/api/auth/login",
            new LoginRequest(email, password),
            postLogoutXsrf);

        var loginRes = await client.SendAsync(loginReq);
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var postLoginXsrf = ExtractCookieValue(loginRes, "XSRF-TOKEN");
        postLoginXsrf.Should().NotBeNullOrWhiteSpace();
        postLoginXsrf.Should().NotBe(postLogoutXsrf, "XSRF-TOKEN must rotate after login");
    }

    [Fact]
    public async Task DigestJobEndpoints_EnforceDualCsrfAtomicBatchConfirmRetiredServicesAndCrossUserIsolation()
    {
        // Seed a retired service in Postgres so we can test Locked Decision #6 end-to-end,
        // and clean it up in finally so shared PostgresContainerFixture catalog stays pristine.
        const string retiredServiceCode = "RETIRED_TICKER";
        await using (var db = _dbFixture.CreateDbContext())
        {
            if (!await db.Services.AnyAsync(s => s.Service == retiredServiceCode))
            {
                db.Services.Add(new ServiceCatalogItem { Service = retiredServiceCode });
                db.ServiceAllowedSources.Add(new ServiceAllowedSource
                {
                    Service = retiredServiceCode,
                    DataSource = DataSourceIds.Databento
                });
                db.PublicServices.Add(new PublicServiceCatalog
                {
                    Service = retiredServiceCode,
                    DisplayName = "Retired Legacy Ticker",
                    Description = "No longer offered to new digests.",
                    Category = "Equities",
                    SortOrder = 99,
                    IsActive = false
                });
                await db.SaveChangesAsync();
            }
        }

        try
        {
            using var userAClient = CreateClientNoRedirects();
            var (userA, xsrfA) = await RegisterAndAuthenticateAsync(userAClient, "usera");

            using var userBClient = CreateClientNoRedirects();
            var (_, xsrfB) = await RegisterAndAuthenticateAsync(userBClient, "userb");

            // Verify separate public catalog endpoints omit costPerRequest
            var catalogSourcesRes = await userAClient.GetAsync("/api/catalog/datasources");
            catalogSourcesRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var catalogSourcesJson = await catalogSourcesRes.Content.ReadAsStringAsync();
            catalogSourcesJson.Should().NotContain("costPerRequest");

            var compatRes = await userAClient.GetAsync("/api/catalog/compatibility");
            compatRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var compat = await compatRes.Content.ReadFromJsonAsync<Dictionary<string, List<string>>>(JsonOptions);
            compat!["NVDA_TICKER"].Should().Contain(DataSourceIds.Databento).And.Contain(DataSourceIds.ApifySentiment);

            // User A creates a digest job
            using var createReq = CreateMutatingJsonRequest(
                HttpMethod.Post,
                "/api/digest/jobs",
                new CreateDigestJobRequest(
                    "08:00",
                    "User A Morning",
                    true,
                    [new DigestServiceSelectionInputDto("NVDA_TICKER", 0, [DataSourceIds.Databento])]),
                xsrfA);

            var createRes = await userAClient.SendAsync(createReq);
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var jobA = await createRes.Content.ReadFromJsonAsync<DigestJobDto>(JsonOptions);
            jobA.Should().NotBeNull();

            // Dual CSRF check 1: Missing X-CSRF header -> 403
            using var missingCustomHeaderReq = new HttpRequestMessage(HttpMethod.Put, $"/api/digest/jobs/{jobA!.JobId}")
            {
                Content = JsonContent.Create(new UpdateDigestJobRequest("08:30", "No Header", true, []))
            };
            missingCustomHeaderReq.Headers.Add("X-XSRF-TOKEN", xsrfA);
            var resNoCustomHeader = await userAClient.SendAsync(missingCustomHeaderReq);
            resNoCustomHeader.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Dual CSRF check 2: Missing X-XSRF-TOKEN header -> 403
            using var missingTokenReq = new HttpRequestMessage(HttpMethod.Put, $"/api/digest/jobs/{jobA.JobId}")
            {
                Content = JsonContent.Create(new UpdateDigestJobRequest("08:30", "No Token", true, []))
            };
            missingTokenReq.Headers.Add("X-CSRF", "1");
            var resNoToken = await userAClient.SendAsync(missingTokenReq);
            resNoToken.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Atomic batch Confirm save: illegal source rolls back / rejects with 400 and preserves previous selections
            using var invalidSourceReq = CreateMutatingJsonRequest(
                HttpMethod.Put,
                $"/api/digest/jobs/{jobA.JobId}",
                new UpdateDigestJobRequest(
                    "09:00",
                    "Should Rollback",
                    true,
                    [
                        new DigestServiceSelectionInputDto("NVDA_TICKER", 0, [DataSourceIds.Databento]),
                        new DigestServiceSelectionInputDto("TEST_MOCK", 1, [DataSourceIds.Databento]) // illegal for TEST_MOCK
                    ]),
                xsrfA);

            var invalidSourceRes = await userAClient.SendAsync(invalidSourceReq);
            invalidSourceRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var jobsAfterFailedSave = await userAClient.GetFromJsonAsync<List<DigestJobDto>>("/api/digest/jobs", JsonOptions);
            jobsAfterFailedSave!.Single(j => j.JobId == jobA.JobId).TriggerTimeStamp.Should().Be("08:00");

            // Retired service check 1: Newly adding RETIRED_TICKER is rejected with 400
            using var addRetiredReq = CreateMutatingJsonRequest(
                HttpMethod.Put,
                $"/api/digest/jobs/{jobA.JobId}",
                new UpdateDigestJobRequest(
                    "08:00",
                    "Try Adding Retired",
                    true,
                    [new DigestServiceSelectionInputDto(retiredServiceCode, 0, [DataSourceIds.Databento])]),
                xsrfA);
            var addRetiredRes = await userAClient.SendAsync(addRetiredReq);
            addRetiredRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Retired service check 2: Pre-attach RETIRED_TICKER in DB -> keeping it OR removing it succeeds!
            await using (var db = _dbFixture.CreateDbContext())
            {
                db.UserSelectedServices.Add(new UserSelectedService
                {
                    Uuid = userA.Uuid,
                    JobId = jobA.JobId,
                    Service = retiredServiceCode,
                    DisplayOrder = 1,
                    SelectedSources =
                    [
                        new UserSelectedSource
                        {
                            Uuid = userA.Uuid,
                            JobId = jobA.JobId,
                            Service = retiredServiceCode,
                            DataSource = DataSourceIds.Databento
                        }
                    ]
                });
                await db.SaveChangesAsync();
            }

            using var keepRetiredReq = CreateMutatingJsonRequest(
                HttpMethod.Put,
                $"/api/digest/jobs/{jobA.JobId}",
                new UpdateDigestJobRequest(
                    "08:30",
                    "Keep Existing Retired",
                    true,
                    [
                        new DigestServiceSelectionInputDto("NVDA_TICKER", 0, [DataSourceIds.Databento, DataSourceIds.ApifySentiment]),
                        new DigestServiceSelectionInputDto(retiredServiceCode, 1, [DataSourceIds.Databento])
                    ]),
                xsrfA);
            var keepRetiredRes = await userAClient.SendAsync(keepRetiredReq);
            keepRetiredRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var keptDto = await keepRetiredRes.Content.ReadFromJsonAsync<DigestJobDto>(JsonOptions);
            keptDto!.SelectedServices.Should().HaveCount(2);

            // Removing the retired service succeeds cleanly
            using var removeRetiredReq = CreateMutatingJsonRequest(
                HttpMethod.Put,
                $"/api/digest/jobs/{jobA.JobId}",
                new UpdateDigestJobRequest(
                    "08:30",
                    "Removed Retired",
                    true,
                    [new DigestServiceSelectionInputDto("NVDA_TICKER", 0, [DataSourceIds.Databento])]),
                xsrfA);
            var removeRetiredRes = await userAClient.SendAsync(removeRetiredReq);
            removeRetiredRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Cross-user isolation: User B cannot see, update, reorder, or delete User A's job
            var userBJobs = await userBClient.GetFromJsonAsync<List<DigestJobDto>>("/api/digest/jobs", JsonOptions);
            userBJobs.Should().NotContain(j => j.JobId == jobA.JobId);

            using var crossUserPut = CreateMutatingJsonRequest(
                HttpMethod.Put,
                $"/api/digest/jobs/{jobA.JobId}",
                new UpdateDigestJobRequest("09:00", "Hijack", true, []),
                xsrfB);
            (await userBClient.SendAsync(crossUserPut)).StatusCode.Should().Be(HttpStatusCode.NotFound);

            using var crossUserDelete = CreateMutatingJsonRequest(
                HttpMethod.Delete,
                $"/api/digest/jobs/{jobA.JobId}",
                payload: null,
                xsrfB);
            (await userBClient.SendAsync(crossUserDelete)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            await using var cleanupDb = _dbFixture.CreateDbContext();
            var retired = await cleanupDb.Services.FirstOrDefaultAsync(s => s.Service == retiredServiceCode);
            if (retired is not null)
            {
                cleanupDb.Services.Remove(retired);
                await cleanupDb.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task AccountEndpoints_ProfileRenameAndPasswordChangeRotateXsrfAndSupportEnterpriseSubscription()
    {
        using var client = CreateClientNoRedirects();
        var (user, initialXsrf) = await RegisterAndAuthenticateAsync(client, "acct");

        // 1. Rename userName via PUT /api/account/profile -> rotates XSRF-TOKEN
        var renamedUserName = $"{user.UserName}_Renamed";
        using var renameReq = CreateMutatingJsonRequest(
            HttpMethod.Put,
            "/api/account/profile",
            new UpdateProfileRequest(renamedUserName, user.Email),
            initialXsrf);

        var renameRes = await client.SendAsync(renameReq);
        renameRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedProfile = await renameRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        updatedProfile!.UserName.Should().Be(renamedUserName);

        var rotatedXsrfAfterRename = ExtractCookieValue(renameRes, "XSRF-TOKEN");
        rotatedXsrfAfterRename.Should().NotBeNullOrWhiteSpace();
        rotatedXsrfAfterRename.Should().NotBe(initialXsrf, "XSRF-TOKEN must rotate after RefreshSignInAsync on profile rename");

        // 2. Subsequent mutating request (PUT /api/account/subscription -> Enterprise) succeeds immediately using rotated XSRF-TOKEN
        using var subReq = CreateMutatingJsonRequest(
            HttpMethod.Put,
            "/api/account/subscription",
            new UpdateSubscriptionRequest("enterprise"),
            rotatedXsrfAfterRename!);

        var subRes = await client.SendAsync(subReq);
        subRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var subProfile = await subRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        subProfile!.SubscriptionPlan.Should().Be("Enterprise");

        // 3. Changing password also rotates XSRF-TOKEN cleanly
        using var pwdReq = CreateMutatingJsonRequest(
            HttpMethod.Put,
            "/api/account/password",
            new ChangePasswordRequest("Password123!", "NewPassword456!"),
            rotatedXsrfAfterRename!);

        var pwdRes = await client.SendAsync(pwdReq);
        pwdRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var rotatedXsrfAfterPwd = ExtractCookieValue(pwdRes, "XSRF-TOKEN");
        rotatedXsrfAfterPwd.Should().NotBeNullOrWhiteSpace();
        rotatedXsrfAfterPwd.Should().NotBe(rotatedXsrfAfterRename, "XSRF-TOKEN must rotate after RefreshSignInAsync on password change");

        // 4. Subsequent mutating request succeeds using the newly rotated token
        using var proSubReq = CreateMutatingJsonRequest(
            HttpMethod.Put,
            "/api/account/subscription",
            new UpdateSubscriptionRequest("Pro"),
            rotatedXsrfAfterPwd!);

        var proSubRes = await client.SendAsync(proSubReq);
        proSubRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await proSubRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions))!.SubscriptionPlan.Should().Be("Pro");
    }

    public void Dispose() => _factory.Dispose();

    private HttpClient CreateClientNoRedirects() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private static async Task<(AuthUserDto User, string XsrfToken)> RegisterAndAuthenticateAsync(
        HttpClient client,
        string prefix)
    {
        var csrfRes = await client.GetAsync("/api/auth/csrf");
        csrfRes.EnsureSuccessStatusCode();
        var anonXsrf = ExtractCookieValue(csrfRes, "XSRF-TOKEN")!;

        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var req = CreateMutatingJsonRequest(
            HttpMethod.Post,
            "/api/auth/register",
            new RegisterRequest($"{prefix}_{suffix}", $"{prefix}_{suffix}@example.com", "Password123!"),
            anonXsrf);

        var res = await client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var user = (await res.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions))!;
        var rotatedXsrf = ExtractCookieValue(res, "XSRF-TOKEN")!;
        return (user, rotatedXsrf);
    }

    private static HttpRequestMessage CreateMutatingJsonRequest(
        HttpMethod method,
        string url,
        object? payload,
        string xsrfToken)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-CSRF", "1");
        req.Headers.Add("X-XSRF-TOKEN", xsrfToken);
        if (payload is not null)
        {
            req.Content = JsonContent.Create(payload);
        }

        return req;
    }

    private static string? ExtractCookieValue(HttpResponseMessage response, string cookieName)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            return null;
        }

        var prefix = $"{cookieName}=";
        foreach (var header in setCookies)
        {
            var firstSegment = header.Split(';', 2)[0].Trim();
            if (firstSegment.StartsWith(prefix, StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(firstSegment[prefix.Length..]);
            }
        }

        return null;
    }

    public sealed class StockEmailWebApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;

        public StockEmailWebApiFactory(string connectionString)
        {
            _connectionString = connectionString;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("test");
            builder.UseSetting("ConnectionStrings:Postgres", _connectionString);
            builder.UseSetting("WebApi:AutoSeedDevelopmentData", "false");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = _connectionString,
                    ["WebApi:AutoSeedDevelopmentData"] = "false"
                });
            });
        }
    }
}
