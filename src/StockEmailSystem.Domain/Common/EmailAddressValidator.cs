using System.Net.Mail;

namespace StockEmailSystem.Domain.Common;

/// <summary>
/// Validates and normalizes recipient email addresses across DBAccessor and Scheduler boundaries.
/// </summary>
public static class EmailAddressValidator
{
    public const int MaxLength = 320;

    public static Result<string> NormalizeAndValidate(string? rawEmail)
    {
        if (string.IsNullOrWhiteSpace(rawEmail))
        {
            return Result.Failure<string>("email cannot be empty.");
        }

        var normalized = rawEmail.Trim();
        if (normalized.Length > MaxLength ||
            !MailAddress.TryCreate(normalized, out var parsed) ||
            !string.Equals(parsed.Address, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<string>("email must be a valid email address.");
        }

        return Result.Success(normalized);
    }
}
