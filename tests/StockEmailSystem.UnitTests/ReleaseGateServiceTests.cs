using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.EmailDelivery.Configuration;
using StockEmailSystem.EmailDelivery.Delivery;
using StockEmailSystem.EmailDelivery.Queue;

namespace StockEmailSystem.UnitTests;

public sealed class ReleaseGateServiceTests
{
    private static readonly DateOnly EtDate = new(2026, 12, 3);
    private static readonly TriggerTimeSlot Slot = TriggerTimeSlot.Create("08:00").Value;
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ReleaseSlotAsync_SendsQueuedJobsAndMarksUnreadyActiveJobsReleaseRequested()
    {
        // Arrange
        var readyJobId = Guid.NewGuid();
        var lateJobId = Guid.NewGuid();
        var userUuid = Guid.NewGuid();
        var readyQueueId = Guid.NewGuid();

        var jobRepo = Substitute.For<IUserJobRepository>();
        jobRepo.GetEnabledJobsForSlotAsync(Slot, Arg.Any<CancellationToken>())
            .Returns([
                new UserJob { JobId = readyJobId, Uuid = userUuid, TriggerTimeStamp = "08:00", IsEnabled = true, User = new User { Uuid = userUuid, Email = "ready@example.com" } },
                new UserJob { JobId = lateJobId, Uuid = userUuid, TriggerTimeStamp = "08:00", IsEnabled = true, User = new User { Uuid = userUuid, Email = "late@example.com" } }
            ]);

        var queuedItem = new EmailQueueItem
        {
            QueueId = readyQueueId,
            JobId = readyJobId,
            UserUuid = userUuid,
            EtDate = EtDate,
            TimeSlot = "08:00",
            Status = EmailQueueStatus.Queued,
            RecipientEmail = "ready@example.com",
            RawMime = "From: digest@example.com\r\nTo: ready@example.com\r\nSubject: Test\r\n\r\nBody"
        };

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        queueRepo.GetPendingReleaseJobsForSlotAsync(EtDate, Slot, Arg.Any<CancellationToken>())
            .Returns([queuedItem]);
        queueRepo.TryClaimForSendingAsync(readyJobId, EtDate, Slot, Arg.Any<CancellationToken>())
            .Returns(queuedItem);
        queueRepo.UpsertReleaseRequestedAsync(lateJobId, userUuid, EtDate, Slot, "late@example.com", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new EmailQueueItem { QueueId = Guid.NewGuid(), JobId = lateJobId, Status = EmailQueueStatus.ReleaseRequested });

        var deliveryClient = Substitute.For<IEmailDeliveryClient>();
        deliveryClient.SendRawMimeAsync(queuedItem.RawMime!, "ready@example.com", readyQueueId, Arg.Any<CancellationToken>())
            .Returns("ses-msg-001");

        var deliveryOptions = Options.Create(new EmailDeliveryOptions
        {
            MaxSendsPerSecond = 10,
            ReleaseGraceWindowMinutes = 20,
            EnableEmailDelivery = true
        });
        using var rateLimiter = new SesTokenBucketRateLimiter(deliveryOptions);

        var gate = new ReleaseGateService(
            queueRepo, jobRepo, deliveryClient, rateLimiter, deliveryOptions,
            new FixedTimeProvider(NowUtc), NullLogger<ReleaseGateService>.Instance);

        // Act
        var result = await gate.ReleaseSlotAsync(EtDate, Slot);

        // Assert
        result.SentCount.Should().Be(1);
        result.DeferredReleaseRequestedCount.Should().Be(1);
        result.FailedCount.Should().Be(0);

        await queueRepo.Received(1).MarkSentAsync(readyQueueId, "ses-msg-001", NowUtc, Arg.Any<CancellationToken>());
        await queueRepo.Received(1).UpsertReleaseRequestedAsync(
            lateJobId, userUuid, EtDate, Slot, "late@example.com",
            Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReleaseSingleJobAsync_WhenDeliveryThrows_MarksFailedWithRetryBudget()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var queueId = Guid.NewGuid();
        var claimed = new EmailQueueItem
        {
            QueueId = queueId,
            JobId = jobId,
            RecipientEmail = "user@example.com",
            RawMime = "From: a@b.com\r\n\r\nBody",
            RetryCount = 0
        };

        var queueRepo = Substitute.For<IEmailQueueRepository>();
        queueRepo.TryClaimForSendingAsync(jobId, EtDate, Slot, Arg.Any<CancellationToken>()).Returns(claimed);

        var deliveryClient = Substitute.For<IEmailDeliveryClient>();
        deliveryClient.SendRawMimeAsync(Arg.Any<string>(), Arg.Any<string>(), queueId, Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new InvalidOperationException("SES throttled"));

        var deliveryOptions = Options.Create(new EmailDeliveryOptions { MaxDeliveryRetries = 3, EnableEmailDelivery = true });
        using var rateLimiter = new SesTokenBucketRateLimiter(deliveryOptions);

        var gate = new ReleaseGateService(
            queueRepo, Substitute.For<IUserJobRepository>(), deliveryClient, rateLimiter, deliveryOptions,
            new FixedTimeProvider(NowUtc), NullLogger<ReleaseGateService>.Instance);

        // Act
        var sent = await gate.ReleaseSingleJobAsync(jobId, EtDate, Slot);

        // Assert
        sent.Should().BeFalse();
        await queueRepo.Received(1).MarkFailedAsync(queueId, "SES throttled", allowRetry: true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SesV2EmailDeliveryClient_UsesInjectedSingletonClientAndReturnsMessageId()
    {
        // Arrange
        var sesSdk = Substitute.For<IAmazonSimpleEmailServiceV2>();
        sesSdk.SendEmailAsync(Arg.Any<SendEmailRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SendEmailResponse { MessageId = "ses-id-42" });

        var client = new SesV2EmailDeliveryClient(
            sesSdk,
            Options.Create(new AwsSesSettings { Region = "us-east-1", AccessKeyId = "ak", SecretAccessKey = "sk" }),
            Options.Create(new EmailDeliveryOptions { FallbackFromAddress = "fallback@example.com" }),
            NullLogger<SesV2EmailDeliveryClient>.Instance);

        var rawMime = "From: Digest Bot <digest@example.com>\r\nTo: sub@example.com\r\nSubject: Hi\r\n\r\nBody";

        // Act
        var messageId = await client.SendRawMimeAsync(rawMime, "sub@example.com", Guid.NewGuid());

        // Assert
        messageId.Should().Be("ses-id-42");
        await sesSdk.Received(1).SendEmailAsync(
            Arg.Is<SendEmailRequest>(r =>
                r.FromEmailAddress == "digest@example.com" &&
                r.Destination.ToAddresses.Contains("sub@example.com")),
            Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
