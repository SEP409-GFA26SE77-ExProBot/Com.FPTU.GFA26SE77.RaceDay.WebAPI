using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Giải thưởng tách khỏi race_events."RewardsJson" thành bảng event_prizes (FK tới giải + cự ly) và
    /// event_prize_awards (VĐV trúng giải + trạng thái trao thưởng). Bỏ hẳn RewardsJson (dữ liệu chữ tự do cũ không chuyển).
    /// Viết tay (không có máy chạy dotnet ef) — snapshot đã cập nhật tương ứng.
    /// </summary>
    [DbContext(typeof(EventDbContext))]
    [Migration("20261204190000_AddEventPrizes")]
    public partial class AddEventPrizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RewardsJson",
                schema: "event",
                table: "race_events");

            migrationBuilder.CreateTable(
                name: "event_prizes",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Gender = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reward = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_prizes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_prizes_event_distances_DistanceId",
                        column: x => x.DistanceId,
                        principalSchema: "event",
                        principalTable: "event_distances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_prizes_race_events_EventId",
                        column: x => x.EventId,
                        principalSchema: "event",
                        principalTable: "race_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "event_prize_awards",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    DistanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrizeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Gender = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reward = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    BankAccountNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    BankAccountHolder = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    BankUpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NotifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PaidAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaidByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    NotReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NotReceivedCount = table.Column<int>(type: "integer", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_prize_awards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_prize_awards_event_prizes_PrizeId",
                        column: x => x.PrizeId,
                        principalSchema: "event",
                        principalTable: "event_prizes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_prize_awards_event_registrations_RegistrationId",
                        column: x => x.RegistrationId,
                        principalSchema: "event",
                        principalTable: "event_registrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_event_prize_awards_race_events_EventId",
                        column: x => x.EventId,
                        principalSchema: "event",
                        principalTable: "race_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_prizes_DistanceId_Gender_Rank",
                schema: "event",
                table: "event_prizes",
                columns: new[] { "DistanceId", "Gender", "Rank" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_prizes_EventId",
                schema: "event",
                table: "event_prizes",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_DistanceId",
                schema: "event",
                table: "event_prize_awards",
                column: "DistanceId");

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_EventId_Status",
                schema: "event",
                table: "event_prize_awards",
                columns: new[] { "EventId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_PrizeId",
                schema: "event",
                table: "event_prize_awards",
                column: "PrizeId");

            migrationBuilder.CreateIndex(
                name: "IX_event_prize_awards_RegistrationId",
                schema: "event",
                table: "event_prize_awards",
                column: "RegistrationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "event_prize_awards",
                schema: "event");

            migrationBuilder.DropTable(
                name: "event_prizes",
                schema: "event");

            migrationBuilder.AddColumn<string>(
                name: "RewardsJson",
                schema: "event",
                table: "race_events",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");
        }
    }
}
