using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace StockEmailSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialV2Schema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                name: "services",
                columns: table => new
                {
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    acceptsDatabento = table.Column<bool>(type: "boolean", nullable: false),
                    acceptsApifySentiment = table.Column<bool>(type: "boolean", nullable: false),
                    acceptsArbitraryDataClient = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_services", x => x.service);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.uuid);
                });

            migrationBuilder.CreateTable(
                name: "users_jobs",
                columns: table => new
                {
                    jobId = table.Column<Guid>(type: "uuid", nullable: false),
                    uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    triggerTimeStamp = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false)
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
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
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
                columns: new[] { "service", "acceptsApifySentiment", "acceptsArbitraryDataClient", "acceptsDatabento" },
                values: new object[,]
                {
                    { "MSFT_TICKER", true, true, true },
                    { "NVDA_TICKER", true, true, true },
                    { "TEST_MOCK", false, true, false }
                });

            migrationBuilder.InsertData(
                table: "users",
                columns: new[] { "uuid", "email", "username" },
                values: new object[] { new Guid("11111111-1111-1111-1111-111111111111"), "tyler.s.kelly1010@gmail.com", "Tyler" });

            migrationBuilder.InsertData(
                table: "users_jobs",
                columns: new[] { "jobId", "triggerTimeStamp", "uuid" },
                values: new object[] { new Guid("22222222-2222-2222-2222-222222222222"), "08:00", new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.InsertData(
                table: "user_selected_services",
                columns: new[] { "jobId", "service", "uuid" },
                values: new object[,]
                {
                    { new Guid("22222222-2222-2222-2222-222222222222"), "MSFT_TICKER", new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("22222222-2222-2222-2222-222222222222"), "NVDA_TICKER", new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("22222222-2222-2222-2222-222222222222"), "TEST_MOCK", new Guid("11111111-1111-1111-1111-111111111111") }
                });

            migrationBuilder.InsertData(
                table: "user_selected_sources",
                columns: new[] { "dataSource", "jobId", "service", "uuid" },
                values: new object[,]
                {
                    { "Databento", new Guid("22222222-2222-2222-2222-222222222222"), "MSFT_TICKER", new Guid("11111111-1111-1111-1111-111111111111") },
                    { "ApifySentiment", new Guid("22222222-2222-2222-2222-222222222222"), "NVDA_TICKER", new Guid("11111111-1111-1111-1111-111111111111") },
                    { "Databento", new Guid("22222222-2222-2222-2222-222222222222"), "NVDA_TICKER", new Guid("11111111-1111-1111-1111-111111111111") },
                    { "ArbitraryDataClient", new Guid("22222222-2222-2222-2222-222222222222"), "TEST_MOCK", new Guid("11111111-1111-1111-1111-111111111111") }
                });

            migrationBuilder.CreateIndex(
                name: "IX_user_selected_services_service",
                table: "user_selected_services",
                column: "service");

            migrationBuilder.CreateIndex(
                name: "IX_user_selected_sources_dataSource",
                table: "user_selected_sources",
                column: "dataSource");

            migrationBuilder.CreateIndex(
                name: "IX_users_jobs_triggerTimeStamp",
                table: "users_jobs",
                column: "triggerTimeStamp");

            migrationBuilder.CreateIndex(
                name: "IX_users_jobs_uuid_jobId",
                table: "users_jobs",
                columns: new[] { "uuid", "jobId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_selected_sources");

            migrationBuilder.DropTable(
                name: "datasources");

            migrationBuilder.DropTable(
                name: "user_selected_services");

            migrationBuilder.DropTable(
                name: "services");

            migrationBuilder.DropTable(
                name: "users_jobs");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
