using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using StockEmailSystem.EmailFactory.Configuration;

namespace StockEmailSystem.EmailFactory.Delivery;

/// <summary>
/// Writes rendered <see cref="MimeMessage"/> instances to .eml files on local disk
/// in place of Amazon SES dispatch during prototyping.
/// </summary>
public sealed class FileSystemEmailWriter : IEmailFileWriter
{
    private readonly EmailFactoryOptions _options;
    private readonly ILogger<FileSystemEmailWriter> _logger;
    private readonly string _baseDirectory;

    public FileSystemEmailWriter(
        IOptions<EmailFactoryOptions> options,
        ILogger<FileSystemEmailWriter> logger,
        IHostEnvironment? hostEnvironment = null)
    {
        _options = options.Value;
        _logger = logger;
        _baseDirectory = string.IsNullOrWhiteSpace(hostEnvironment?.ContentRootPath)
            ? AppContext.BaseDirectory
            : hostEnvironment.ContentRootPath;
    }

    public async Task<string> WriteEmailAsync(
        MimeMessage message,
        Guid correlationId,
        DateTimeOffset generatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var outputDirectory = ResolveOutputDirectory(_options.OutputDirectory, _baseDirectory);
        Directory.CreateDirectory(outputDirectory);

        var timestamp = generatedAtUtc.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var fileName = $"digest-{timestamp}-{correlationId:N}.eml";
        var fullPath = Path.Combine(outputDirectory, fileName);

        await using var stream = new FileStream(
            fullPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            useAsync: true);

        await message.WriteToAsync(stream, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        _logger.LogInformation(
            "EmailFactory saved MIME digest for CorrelationId {CorrelationId} to {FilePath}",
            correlationId,
            fullPath);

        return fullPath;
    }

    private static string ResolveOutputDirectory(string configuredPath, string baseDirectory)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath) ? "emails" : configuredPath;
        return Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(baseDirectory, path));
    }
}
