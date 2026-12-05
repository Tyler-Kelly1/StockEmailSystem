using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace StockEmailSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialV3Schema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: true),
                    SecurityStamp = table.Column<string>(type: "text", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "data_combination_cache",
                columns: table => new
                {
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    canonical_sources_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    et_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_slot = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    prompt_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_degraded = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    report_json = table.Column<string>(type: "jsonb", nullable: true),
                    owner_worker_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    locked_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retry_after_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    error_message = table.Column<string>(type: "text", nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_combination_cache", x => new { x.service, x.canonical_sources_key, x.et_date, x.time_slot, x.prompt_hash });
                });

            migrationBuilder.CreateTable(
                name: "data_protection_keys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FriendlyName = table.Column<string>(type: "text", nullable: true),
                    Xml = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_protection_keys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "datasources",
                columns: table => new
                {
                    dataSource = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    costPerRequest = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_datasources", x => x.dataSource);
                });

            migrationBuilder.CreateTable(
                name: "in_flight_webhook_runs",
                columns: table => new
                {
                    run_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    data_source_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    et_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_slot = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    default_dataset_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    services_json = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    timeout_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    error_message = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_in_flight_webhook_runs", x => x.run_id);
                });

            migrationBuilder.CreateTable(
                name: "raw_data_cache",
                columns: table => new
                {
                    data_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    et_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_slot = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    payload_json = table.Column<string>(type: "jsonb", nullable: true),
                    owner_worker_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    locked_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retry_after_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    error_message = table.Column<string>(type: "text", nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_raw_data_cache", x => new { x.data_source, x.service, x.et_date, x.time_slot });
                });

            migrationBuilder.CreateTable(
                name: "services",
                columns: table => new
                {
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_services", x => x.service);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "text", nullable: false),
                    ProviderKey = table.Column<string>(type: "text", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoginProvider = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    subscription_plan = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Free"),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.uuid);
                    table.ForeignKey(
                        name: "FK_users_AspNetUsers_uuid",
                        column: x => x.uuid,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "public_datasources",
                columns: table => new
                {
                    data_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    badge_label = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_public_datasources", x => x.data_source);
                    table.ForeignKey(
                        name: "FK_public_datasources_datasources_data_source",
                        column: x => x.data_source,
                        principalTable: "datasources",
                        principalColumn: "dataSource",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "webhook_job_waiters",
                columns: table => new
                {
                    waiter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    et_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_slot = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_immediately = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_webhook_job_waiters", x => x.waiter_id);
                    table.ForeignKey(
                        name: "FK_webhook_job_waiters_in_flight_webhook_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "in_flight_webhook_runs",
                        principalColumn: "run_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "public_services",
                columns: table => new
                {
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_public_services", x => x.service);
                    table.ForeignKey(
                        name: "FK_public_services_services_service",
                        column: x => x.service,
                        principalTable: "services",
                        principalColumn: "service",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_allowed_sources",
                columns: table => new
                {
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    data_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_allowed_sources", x => new { x.service, x.data_source });
                    table.ForeignKey(
                        name: "FK_service_allowed_sources_datasources_data_source",
                        column: x => x.data_source,
                        principalTable: "datasources",
                        principalColumn: "dataSource",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_service_allowed_sources_services_service",
                        column: x => x.service,
                        principalTable: "services",
                        principalColumn: "service",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "email_queue",
                columns: table => new
                {
                    queue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    et_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_slot = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    subject = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    raw_mime = table.Column<string>(type: "text", nullable: true),
                    service_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_degraded = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    release_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    release_grace_until_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ses_message_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    retry_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_queue", x => x.queue_id);
                    table.UniqueConstraint("UQ_email_queue_job_slot", x => new { x.job_id, x.et_date, x.time_slot });
                    table.ForeignKey(
                        name: "FK_email_queue_users_user_uuid",
                        column: x => x.user_uuid,
                        principalTable: "users",
                        principalColumn: "uuid",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "users_jobs",
                columns: table => new
                {
                    jobId = table.Column<Guid>(type: "uuid", nullable: false),
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    triggerTimeStamp = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users_jobs", x => x.jobId);
                    table.UniqueConstraint("AK_users_jobs_uuid_jobId", x => new { x.uuid, x.jobId });
                    table.ForeignKey(
                        name: "FK_users_jobs_users_uuid",
                        column: x => x.uuid,
                        principalTable: "users",
                        principalColumn: "uuid",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_selected_services",
                columns: table => new
                {
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    jobId = table.Column<Guid>(type: "uuid", nullable: false),
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_selected_services", x => new { x.uuid, x.jobId, x.service });
                    table.ForeignKey(
                        name: "FK_user_selected_services_services_service",
                        column: x => x.service,
                        principalTable: "services",
                        principalColumn: "service",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_selected_services_users_jobs_uuid_jobId",
                        columns: x => new { x.uuid, x.jobId },
                        principalTable: "users_jobs",
                        principalColumns: new[] { "uuid", "jobId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_selected_sources",
                columns: table => new
                {
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    jobId = table.Column<Guid>(type: "uuid", nullable: false),
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dataSource = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_selected_sources", x => new { x.uuid, x.jobId, x.service, x.dataSource });
                    table.ForeignKey(
                        name: "FK_user_selected_sources_datasources_dataSource",
                        column: x => x.dataSource,
                        principalTable: "datasources",
                        principalColumn: "dataSource",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_selected_sources_user_selected_services_uuid_jobId_ser~",
                        columns: x => new { x.uuid, x.jobId, x.service },
                        principalTable: "user_selected_services",
                        principalColumns: new[] { "uuid", "jobId", "service" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "datasources",
                columns: new[] { "dataSource", "costPerRequest" },
                values: new object[,]
                {
                    { "ApifySentiment", null },
                    { "ArbitraryDataClient", null },
                    { "Databento", null }
                });

            migrationBuilder.InsertData(
                table: "services",
                column: "service",
                values: new object[]
                {
                    "MSFT_TICKER",
                    "NVDA_TICKER",
                    "TEST_MOCK"
                });

            migrationBuilder.InsertData(
                table: "public_datasources",
                columns: new[] { "data_source", "badge_label", "description", "display_name", "is_active", "sort_order" },
                values: new object[,]
                {
                    { "ApifySentiment", "Sentiment", "Aggregated news and social sentiment intelligence for supported tickers.", "Apify Stock Sentiment", true, 2 },
                    { "ArbitraryDataClient", "Mock", "Deterministic mock payload for end-to-end verification and preview testing.", "Test Mock Source", true, 99 },
                    { "Databento", "Market Data", "Official US equities daily OHLCV market pricing and volume bars.", "Databento Market Prices", true, 1 }
                });

            migrationBuilder.InsertData(
                table: "public_services",
                columns: new[] { "service", "category", "description", "display_name", "is_active", "sort_order" },
                values: new object[,]
                {
                    { "MSFT_TICKER", "Equities", "Daily price action, volume, and market sentiment digest for Microsoft Corporation.", "Microsoft (MSFT)", true, 2 },
                    { "NVDA_TICKER", "Equities", "Daily price action, volume, and market sentiment digest for NVIDIA Corporation.", "NVIDIA (NVDA)", true, 1 },
                    { "TEST_MOCK", "Testing", "Deterministic mock market source for pipeline and email preview verification.", "Test Mock Digest", true, 99 }
                });

            migrationBuilder.InsertData(
                table: "service_allowed_sources",
                columns: new[] { "data_source", "service" },
                values: new object[,]
                {
                    { "ApifySentiment", "MSFT_TICKER" },
                    { "ArbitraryDataClient", "MSFT_TICKER" },
                    { "Databento", "MSFT_TICKER" },
                    { "ApifySentiment", "NVDA_TICKER" },
                    { "ArbitraryDataClient", "NVDA_TICKER" },
                    { "Databento", "NVDA_TICKER" },
                    { "ArbitraryDataClient", "TEST_MOCK" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_data_combination_cache_expires_at",
                table: "data_combination_cache",
                column: "expires_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_data_combination_cache_pending_lease",
                table: "data_combination_cache",
                column: "locked_until_utc",
                filter: "status = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "IX_email_queue_release_window",
                table: "email_queue",
                columns: new[] { "status", "release_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_email_queue_sent_cleanup",
                table: "email_queue",
                column: "sent_at_utc",
                filter: "status = 'SENT' AND raw_mime IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_email_queue_user_sent",
                table: "email_queue",
                columns: new[] { "user_uuid", "sent_at_utc" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_in_flight_webhook_runs_slot_lookup",
                table: "in_flight_webhook_runs",
                columns: new[] { "data_source_id", "et_date", "time_slot", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_in_flight_webhook_runs_timeout",
                table: "in_flight_webhook_runs",
                column: "timeout_at_utc",
                filter: "status = 'AWAITING_WEBHOOK'");

            migrationBuilder.CreateIndex(
                name: "IX_raw_data_cache_expires_at",
                table: "raw_data_cache",
                column: "expires_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_raw_data_cache_pending_lease",
                table: "raw_data_cache",
                column: "locked_until_utc",
                filter: "status = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "IX_service_allowed_sources_data_source",
                table: "service_allowed_sources",
                column: "data_source");

            migrationBuilder.CreateIndex(
                name: "IX_user_selected_services_service",
                table: "user_selected_services",
                column: "service");

            migrationBuilder.CreateIndex(
                name: "IX_user_selected_sources_dataSource",
                table: "user_selected_sources",
                column: "dataSource");

            migrationBuilder.CreateIndex(
                name: "IX_users_jobs_enabled_slot",
                table: "users_jobs",
                columns: new[] { "is_enabled", "triggerTimeStamp" });

            migrationBuilder.CreateIndex(
                name: "IX_users_jobs_triggerTimeStamp",
                table: "users_jobs",
                column: "triggerTimeStamp");

            migrationBuilder.CreateIndex(
                name: "IX_users_jobs_uuid_jobId",
                table: "users_jobs",
                columns: new[] { "uuid", "jobId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_webhook_job_waiters_job_lookup",
                table: "webhook_job_waiters",
                columns: new[] { "job_id", "et_date", "time_slot", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "UQ_webhook_job_waiters_run_job",
                table: "webhook_job_waiters",
                columns: new[] { "run_id", "job_id", "et_date", "time_slot", "correlation_id" },
                unique: true);

            migrationBuilder.Sql("ALTER TABLE public.raw_data_cache SET UNLOGGED;");
            migrationBuilder.Sql("ALTER TABLE public.data_combination_cache SET UNLOGGED;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "data_combination_cache");

            migrationBuilder.DropTable(
                name: "data_protection_keys");

            migrationBuilder.DropTable(
                name: "email_queue");

            migrationBuilder.DropTable(
                name: "public_datasources");

            migrationBuilder.DropTable(
                name: "public_services");

            migrationBuilder.DropTable(
                name: "raw_data_cache");

            migrationBuilder.DropTable(
                name: "service_allowed_sources");

            migrationBuilder.DropTable(
                name: "user_selected_sources");

            migrationBuilder.DropTable(
                name: "webhook_job_waiters");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "datasources");

            migrationBuilder.DropTable(
                name: "user_selected_services");

            migrationBuilder.DropTable(
                name: "in_flight_webhook_runs");

            migrationBuilder.DropTable(
                name: "services");

            migrationBuilder.DropTable(
                name: "users_jobs");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "AspNetUsers");
        }
    }
}
