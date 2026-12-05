namespace StockEmailSystem.UserConfig.Contracts;

// Auth DTOs
public sealed record AuthUserDto(
    Guid Uuid,
    string UserName,
    string Email,
    string SubscriptionPlan);

public sealed record RegisterRequest(
    string UserName,
    string Email,
    string Password);

public sealed record LoginRequest(
    string EmailOrUserName,
    string Password);

// Account DTOs
public sealed record AccountProfileDto(
    Guid Uuid,
    string UserName,
    string Email,
    string SubscriptionPlan,
    DateTimeOffset CreatedAtUtc);

public sealed record UpdateProfileRequest(
    string UserName,
    string Email);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);

public sealed record UpdateSubscriptionRequest(
    string SubscriptionPlan);

// Public Catalog DTOs (costPerRequest deliberately omitted)
public sealed record PublicServiceDto(
    string Service,
    string DisplayName,
    string Description,
    string Category,
    int SortOrder,
    bool IsActive);

public sealed record PublicDataSourceDto(
    string DataSource,
    string DisplayName,
    string Description,
    string BadgeLabel,
    int SortOrder,
    bool IsActive);

public sealed record ValidSlotsResponse(
    IReadOnlyList<string> ValidSlots);

// Digest / JobFactory DTOs
public sealed record DigestServiceSelectionDto(
    string Service,
    int DisplayOrder,
    IReadOnlyList<string> DataSources);

public sealed record DigestJobDto(
    Guid JobId,
    string TriggerTimeStamp,
    string? DisplayName,
    bool IsEnabled,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<DigestServiceSelectionDto> SelectedServices);

public sealed record DigestServiceSelectionInputDto(
    string Service,
    int DisplayOrder,
    IReadOnlyList<string> DataSources);

public sealed record CreateDigestJobRequest(
    string TriggerTimeStamp,
    string? DisplayName = null,
    bool IsEnabled = true,
    IReadOnlyList<DigestServiceSelectionInputDto>? SelectedServices = null);

public sealed record UpdateDigestJobRequest(
    string TriggerTimeStamp,
    string? DisplayName,
    bool IsEnabled,
    IReadOnlyList<DigestServiceSelectionInputDto> SelectedServices);

public sealed record UpdateServiceOrderRequest(
    IReadOnlyList<string> OrderedServices);

// History DTOs
public sealed record EmailHistoryItemDto(
    Guid QueueId,
    Guid JobId,
    string EtDate,
    string TimeSlot,
    string Status,
    string RecipientEmail,
    string Subject,
    int ServiceCount,
    bool IsDegraded,
    DateTimeOffset? SentAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record EmailHistoryStatsDto(
    int TotalSent,
    DateTimeOffset? LastSentAtUtc);

public sealed record EmailHistoryResponseDto(
    IReadOnlyList<EmailHistoryItemDto> Items,
    EmailHistoryStatsDto Stats);
