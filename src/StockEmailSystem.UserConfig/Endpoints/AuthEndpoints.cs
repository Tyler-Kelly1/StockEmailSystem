using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Infrastructure.Identity;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.UserConfig.Contracts;
using StockEmailSystem.UserConfig.Security;

namespace StockEmailSystem.UserConfig.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication");

        group.MapGet("/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .WithName("GetAuthMe")
            .WithSummary("Hydrates the active subscriber session from the HttpOnly Identity cookie and refreshes XSRF-TOKEN.");

        group.MapGet("/csrf", GetCsrfToken)
            .AllowAnonymous()
            .WithName("GetAuthCsrf")
            .WithSummary("Issues a fresh JS-readable XSRF-TOKEN cookie paired with ASP.NET Core Antiforgery.");

        group.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("RegisterUser")
            .WithSummary("Registers a new subscriber atomically across AspNetUsers + users, signs in, and rotates XSRF-TOKEN.");

        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("LoginUser")
            .WithSummary("Authenticates a subscriber via email or username, sets HttpOnly sliding cookie, and rotates XSRF-TOKEN.");

        group.MapPost("/logout", LogoutAsync)
            .RequireAuthorization()
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("LogoutUser")
            .WithSummary("Signs out the subscriber and rotates an anonymous XSRF-TOKEN.");

        return app;
    }

    private static async Task<IResult> GetCurrentUserAsync(
        HttpContext httpContext,
        IUserRepository userRepository,
        ICsrfCookieService csrfCookieService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Unauthorized",
                Detail = "Authentication is required.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var user = await userRepository.GetByUuidAsync(userUuid, cancellationToken);
        if (user is null)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Unauthorized",
                Detail = "Subscriber record not found.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        csrfCookieService.WriteTokenCookie(httpContext);

        return TypedResults.Ok(new AuthUserDto(
            Uuid: user.Uuid,
            UserName: user.UserName,
            Email: user.Email,
            SubscriptionPlan: user.SubscriptionPlan));
    }

    private static IResult GetCsrfToken(HttpContext httpContext, ICsrfCookieService csrfCookieService)
    {
        csrfCookieService.WriteTokenCookie(httpContext);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RegisterAsync(
        HttpContext httpContext,
        [FromBody] RegisterRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        StockEmailDbContext dbContext,
        ICsrfCookieService csrfCookieService,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var userName = request.UserName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;

        if (string.IsNullOrWhiteSpace(userName) || userName.Length is < 2 or > 128)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = "userName must be between 2 and 128 characters.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var emailValidation = EmailAddressValidator.NormalizeAndValidate(email);
        if (emailValidation.IsFailure)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = emailValidation.Error,
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = "Password is required.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (await userManager.FindByEmailAsync(emailValidation.Value) is not null)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Conflict",
                Detail = "An account with that email address already exists.",
                Status = StatusCodes.Status409Conflict
            });
        }

        if (await userManager.FindByNameAsync(userName) is not null)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Conflict",
                Detail = "That username is already taken.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var userUuid = Guid.NewGuid();
        var nowUtc = timeProvider.GetUtcNow();

        var identityUser = new ApplicationUser
        {
            Id = userUuid,
            UserName = userName,
            Email = emailValidation.Value,
            EmailConfirmed = true
        };

        var domainUser = new User
        {
            Uuid = userUuid,
            UserName = userName,
            Email = emailValidation.Value,
            SubscriptionPlan = "Free",
            CreatedAtUtc = nowUtc
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var createResult = await userManager.CreateAsync(identityUser, password);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            var isDuplicate = createResult.Errors.Any(e =>
                e.Code.Contains("Duplicate", StringComparison.OrdinalIgnoreCase));

            return TypedResults.Problem(new ProblemDetails
            {
                Title = isDuplicate ? "Conflict" : "Validation Error",
                Detail = string.Join(" ", createResult.Errors.Select(e => e.Description)),
                Status = isDuplicate ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest
            });
        }

        dbContext.Users.Add(domainUser);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await signInManager.SignInAsync(identityUser, isPersistent: true);
        httpContext.User = await signInManager.CreateUserPrincipalAsync(identityUser);
        csrfCookieService.WriteTokenCookie(httpContext);

        return TypedResults.Created(
            "/api/auth/me",
            new AuthUserDto(
                Uuid: domainUser.Uuid,
                UserName: domainUser.UserName,
                Email: domainUser.Email,
                SubscriptionPlan: domainUser.SubscriptionPlan));
    }

    private static async Task<IResult> LoginAsync(
        HttpContext httpContext,
        [FromBody] LoginRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IUserRepository userRepository,
        ICsrfCookieService csrfCookieService,
        CancellationToken cancellationToken)
    {
        var identifier = request.EmailOrUserName?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;

        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(password))
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Invalid Credentials",
                Detail = "Email/username and password are required.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var identityUser = identifier.Contains('@', StringComparison.Ordinal)
            ? await userManager.FindByEmailAsync(identifier)
            : await userManager.FindByNameAsync(identifier);

        identityUser ??= await userManager.FindByEmailAsync(identifier);

        if (identityUser is null)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Invalid Credentials",
                Detail = "Invalid email/username or password.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var signInResult = await signInManager.PasswordSignInAsync(
            identityUser,
            password,
            isPersistent: true,
            lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Account Locked",
                Detail = "Too many failed sign-in attempts. Please try again later.",
                Status = StatusCodes.Status423Locked
            });
        }

        if (!signInResult.Succeeded)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Invalid Credentials",
                Detail = "Invalid email/username or password.",
                Status = StatusCodes.Status401Unauthorized
            });
        }

        var domainUser = await userRepository.GetByUuidAsync(identityUser.Id, cancellationToken);

        httpContext.User = await signInManager.CreateUserPrincipalAsync(identityUser);
        csrfCookieService.WriteTokenCookie(httpContext);

        return TypedResults.Ok(new AuthUserDto(
            Uuid: identityUser.Id,
            UserName: domainUser?.UserName ?? identityUser.UserName ?? string.Empty,
            Email: domainUser?.Email ?? identityUser.Email ?? string.Empty,
            SubscriptionPlan: domainUser?.SubscriptionPlan ?? "Free"));
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext httpContext,
        SignInManager<ApplicationUser> signInManager,
        ICsrfCookieService csrfCookieService)
    {
        await signInManager.SignOutAsync();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        csrfCookieService.WriteTokenCookie(httpContext);
        return TypedResults.NoContent();
    }
}
