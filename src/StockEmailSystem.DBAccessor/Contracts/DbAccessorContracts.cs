using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.DBAccessor.Contracts;

public sealed record UserDto(
    Guid Uuid,
    string UserName,
    string Email)
{
    public static UserDto FromEntity(User user) =>
        new(user.Uuid, user.UserName, user.Email);
}

public sealed record CreateUserRequest(
    string UserName,
    string Email);

public sealed record UpdateUserRequest(
    string UserName,
    string Email);

public sealed record UserJobDto(
    Guid JobId,
    Guid Uuid,
    string TriggerTimeStamp,
    IReadOnlyList<UserSelectedServiceDto> SelectedServices)
{
    public static UserJobDto FromEntity(UserJob job) =>
        new(
            job.JobId,
            job.Uuid,
            job.TriggerTimeStamp,
            job.SelectedServices
                .OrderBy(s => s.Service, StringComparer.OrdinalIgnoreCase)
                .Select(UserSelectedServiceDto.FromEntity)
                .ToList());
}

public sealed record CreateUserJobRequest(string TriggerTimeStamp);

public sealed record UpdateUserJobRequest(string TriggerTimeStamp);

public sealed record UserSelectedServiceDto(
    Guid Uuid,
    Guid JobId,
    string Service,
    IReadOnlyList<string> DataSources)
{
    public static UserSelectedServiceDto FromEntity(UserSelectedService selected) =>
        new(
            selected.Uuid,
            selected.JobId,
            selected.Service,
            selected.SelectedSources
                .Select(src => src.DataSource)
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                .ToList());
}

public sealed record AddSelectedServiceRequest(string Service);

public sealed record UserSelectedSourceDto(
    Guid Uuid,
    Guid JobId,
    string Service,
    string DataSource)
{
    public static UserSelectedSourceDto FromEntity(UserSelectedSource source) =>
        new(source.Uuid, source.JobId, source.Service, source.DataSource);
}

public sealed record AddSelectedSourceRequest(string DataSource);

public sealed record DataSourceSummaryDto(string DataSource);
