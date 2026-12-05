using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.Domain.Email;

/// <summary>
/// Modular digest email payload assembled by DataBuilder from Data Source Cache reports
/// and rendered into modular HTML/Plain-Text blocks by EmailFactory (MimeKit).
/// </summary>
public sealed record DigestEmailPayload(
    Guid CorrelationId,
    DateTimeOffset GeneratedAtUtc,
    DateOnly EtDate,
    TriggerTimeSlot TimeSlot,
    IReadOnlyList<ServiceDigestBlock> ServiceBlocks,
    DigestExecutiveSummary ExecutiveSummary,
    string? RecipientUserName = null,
    string? RecipientEmail = null,
    Guid? JobId = null,
    Guid? UserUuid = null);

public sealed record ServiceDigestBlock(
    ServiceName Service,
    IReadOnlyList<string> SelectedDataSources,
    ModularLlmReport Analysis,
    IReadOnlyList<DataSourceRawPayload> SourcePayloads,
    IReadOnlyList<string>? DegradedSources = null,
    bool IsUnavailable = false,
    string? UnavailableReason = null);

public sealed record DigestExecutiveSummary(
    int TotalServices,
    int FirstPathCacheHits,
    int SecondPathEnriched,
    int BullishCount,
    int BearishCount,
    int NeutralCount,
    string Headline);
