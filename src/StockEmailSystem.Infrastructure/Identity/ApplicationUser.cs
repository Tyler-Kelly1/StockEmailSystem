using Microsoft.AspNetCore.Identity;

namespace StockEmailSystem.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity user linked 1:1 by shared Guid primary key with domain table "users.uuid".
/// Lives in Infrastructure so StockEmailSystem.Domain remains at zero external NuGet dependencies.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
}
