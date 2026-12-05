using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Infrastructure.Identity;
using StockEmailSystem.Infrastructure.Persistence;
using StockEmailSystem.UserConfig.Contracts;
using StockEmailSystem.UserConfig.Security;

namespace StockEmailSystem.UserConfig.Endpoints;

public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/account")
            .RequireAuthorization()
            .WithTags("Account");

        group.MapGet("/", GetAccountAsync)
            .WithName("GetAccountProfile");

        group.MapPut("/profile", UpdateProfileAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("UpdateAccountProfile");

        group.MapPut("/password", ChangePasswordAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("ChangeAccountPassword");

        group.MapPut("/subscription", UpdateSubscriptionAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("UpdateAccountSubscription");

        group.MapDelete("/", DeleteAccountAsync)
            .AddEndpointFilter<DualCsrfEndpointFilter>()
            .WithName("DeleteAccount");

        return app;
    }

    private static async Task<IResult> GetAccountAsync(
        HttpContext httpContext,
        IUserRepository userRepository,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var user = await userRepository.GetByUuidAsync(userUuid, cancellationToken);
        if (user is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new AccountProfileDto(
            Uuid: user.Uuid,
            UserName: user.UserName,
            Email: user.Email,
            SubscriptionPlan: user.SubscriptionPlan,
            CreatedAtUtc: user.CreatedAtUtc));
    }

    private static async Task<IResult> UpdateProfileAsync(
        HttpContext httpContext,
        [FromBody] UpdateProfileRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        StockEmailDbContext dbContext,
        ICsrfCookieService csrfCookieService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var newUserName = request.UserName?.Trim() ?? string.Empty;
        var newEmail = request.Email?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(newUserName) || newUserName.Length is < 2 or > 128)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = "userName must be between 2 and 128 characters.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var emailValidation = EmailAddressValidator.NormalizeAndValidate(newEmail);
        if (emailValidation.IsFailure)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = emailValidation.Error,
                Status = StatusCodes.Status400BadRequest
            });
        }

        var identityUser = await userManager.FindByIdAsync(userUuid.ToString());
        if (identityUser is null)
        {
            return TypedResults.NotFound();
        }

        var existingByEmail = await userManager.FindByEmailAsync(emailValidation.Value);
        if (existingByEmail is not null && existingByEmail.Id != userUuid)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Conflict",
                Detail = "That email address is already registered to another account.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var existingByName = await userManager.FindByNameAsync(newUserName);
        if (existingByName is not null && existingByName.Id != userUuid)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Conflict",
                Detail = "That username is already taken.",
                Status = StatusCodes.Status409Conflict
            });
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (!string.Equals(identityUser.UserName, newUserName, StringComparison.Ordinal))
        {
            var setNameResult = await userManager.SetUserNameAsync(identityUser, newUserName);
            if (!setNameResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return TypedResults.Problem(new ProblemDetails
                {
                    Title = "Validation Error",
                    Detail = string.Join(" ", setNameResult.Errors.Select(e => e.Description)),
                    Status = StatusCodes.Status400BadRequest
                });
            }
        }

        if (!string.Equals(identityUser.Email, emailValidation.Value, StringComparison.OrdinalIgnoreCase))
        {
            var setEmailResult = await userManager.SetEmailAsync(identityUser, emailValidation.Value);
            if (!setEmailResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return TypedResults.Problem(new ProblemDetails
                {
                    Title = "Validation Error",
                    Detail = string.Join(" ", setEmailResult.Errors.Select(e => e.Description)),
                    Status = StatusCodes.Status400BadRequest
                });
            }
        }

        var domainUser = await dbContext.Users.FirstOrDefaultAsync(u => u.Uuid == userUuid, cancellationToken);
        if (domainUser is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return TypedResults.NotFound();
        }

        domainUser.UserName = newUserName;
        domainUser.Email = emailValidation.Value;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await signInManager.RefreshSignInAsync(identityUser);
        httpContext.User = await signInManager.CreateUserPrincipalAsync(identityUser);
        csrfCookieService.WriteTokenCookie(httpContext);

        return TypedResults.Ok(new AccountProfileDto(
            Uuid: domainUser.Uuid,
            UserName: domainUser.UserName,
            Email: domainUser.Email,
            SubscriptionPlan: domainUser.SubscriptionPlan,
            CreatedAtUtc: domainUser.CreatedAtUtc));
    }

    private static async Task<IResult> ChangePasswordAsync(
        HttpContext httpContext,
        [FromBody] ChangePasswordRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ICsrfCookieService csrfCookieService)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = "currentPassword and newPassword are required.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var identityUser = await userManager.FindByIdAsync(userUuid.ToString());
        if (identityUser is null)
        {
            return TypedResults.NotFound();
        }

        var result = await userManager.ChangePasswordAsync(identityUser, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Password Change Failed",
                Detail = string.Join(" ", result.Errors.Select(e => e.Description)),
                Status = StatusCodes.Status400BadRequest
            });
        }

        await signInManager.RefreshSignInAsync(identityUser);
        httpContext.User = await signInManager.CreateUserPrincipalAsync(identityUser);
        csrfCookieService.WriteTokenCookie(httpContext);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> UpdateSubscriptionAsync(
        HttpContext httpContext,
        [FromBody] UpdateSubscriptionRequest request,
        StockEmailDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var normalizedPlan = request.SubscriptionPlan?.Trim() switch
        {
            var s when string.Equals(s, "Free", StringComparison.OrdinalIgnoreCase) => "Free",
            var s when string.Equals(s, "Pro", StringComparison.OrdinalIgnoreCase) => "Pro",
            var s when string.Equals(s, "Enterprise", StringComparison.OrdinalIgnoreCase) => "Enterprise",
            _ => null
        };

        if (normalizedPlan is null)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Validation Error",
                Detail = "subscriptionPlan must be 'Free', 'Pro', or 'Enterprise'.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        var domainUser = await dbContext.Users.FirstOrDefaultAsync(u => u.Uuid == userUuid, cancellationToken);
        if (domainUser is null)
        {
            return TypedResults.NotFound();
        }

        domainUser.SubscriptionPlan = normalizedPlan;
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(new AccountProfileDto(
            Uuid: domainUser.Uuid,
            UserName: domainUser.UserName,
            Email: domainUser.Email,
            SubscriptionPlan: domainUser.SubscriptionPlan,
            CreatedAtUtc: domainUser.CreatedAtUtc));
    }

    private static async Task<IResult> DeleteAccountAsync(
        HttpContext httpContext,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IUserJobRepository userJobRepository,
        IEmailQueueRepository emailQueueRepository,
        ICsrfCookieService csrfCookieService,
        CancellationToken cancellationToken)
    {
        if (!httpContext.User.TryGetUserUuid(out var userUuid))
        {
            return TypedResults.Unauthorized();
        }

        var identityUser = await userManager.FindByIdAsync(userUuid.ToString());
        if (identityUser is null)
        {
            return TypedResults.NotFound();
        }

        var userJobs = await userJobRepository.GetByUserUuidAsync(userUuid, cancellationToken);
        foreach (var job in userJobs)
        {
            await emailQueueRepository.CancelUnsentForJobAsync(job.JobId, etDate: null, cancellationToken);
        }

        var deleteResult = await userManager.DeleteAsync(identityUser);
        if (!deleteResult.Succeeded)
        {
            return TypedResults.Problem(new ProblemDetails
            {
                Title = "Account Deletion Failed",
                Detail = string.Join(" ", deleteResult.Errors.Select(e => e.Description)),
                Status = StatusCodes.Status400BadRequest
            });
        }

        await signInManager.SignOutAsync();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        csrfCookieService.WriteTokenCookie(httpContext);

        return TypedResults.NoContent();
    }
}
