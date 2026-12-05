using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.DataService.NLP;

public interface IDeepSeekSummarizerClient
{
    Task<ModularLlmReport> SummarizeCombinationAsync(
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<DataSourceRawPayload> rawPayloads,
        IReadOnlyList<DataSourceMetadata> selectedSourceMetadata,
        CancellationToken cancellationToken = default);

    Task<ModularLlmReport> SummarizeCombinationAsync(
        ServiceName service,
        DateOnly etDate,
        TriggerTimeSlot timeSlot,
        IReadOnlyList<DataSourceRawPayload> rawPayloads,
        IReadOnlyList<DataSourceMetadata> selectedSourceMetadata,
        IReadOnlyList<string>? unavailableSources,
        CancellationToken cancellationToken = default) =>
        SummarizeCombinationAsync(service, etDate, timeSlot, rawPayloads, selectedSourceMetadata, cancellationToken);
}
