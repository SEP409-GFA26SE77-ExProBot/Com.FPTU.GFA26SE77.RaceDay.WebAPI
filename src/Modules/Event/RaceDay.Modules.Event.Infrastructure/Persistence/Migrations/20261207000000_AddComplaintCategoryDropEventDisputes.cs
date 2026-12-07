using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Thêm danh mục khiếu nại (event_complaints."Category", dữ liệu cũ = Other; báo lỗi thời gian của Race-staff = ResultTime)
    /// và bỏ bảng event_disputes (phản hồi giải cũ, không màn hình nào dùng).
    /// Viết tay (không có máy chạy dotnet ef) — snapshot đã cập nhật tương ứng.
    /// </summary>
    [DbContext(typeof(EventDbContext))]
    [Migration("20261207000000_AddComplaintCategoryDropEventDisputes")]
    public partial class AddComplaintCategoryDropEventDisputes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "event",
                table: "event_complaints",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.Sql(
                "UPDATE event.event_complaints SET \"Category\" = 'ResultTime' WHERE \"Source\" = 'RaceStaff';");

            migrationBuilder.CreateIndex(
                name: "IX_event_complaints_Category",
                schema: "event",
                table: "event_complaints",
                column: "Category");

            migrationBuilder.DropTable(
                name: "event_disputes",
                schema: "event");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_event_complaints_Category",
                schema: "event",
                table: "event_complaints");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "event",
                table: "event_complaints");

            migrationBuilder.CreateTable(
                name: "event_disputes",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_disputes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_event_disputes_race_events_EventId",
                        column: x => x.EventId,
                        principalSchema: "event",
                        principalTable: "race_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_event_disputes_EventId",
                schema: "event",
                table: "event_disputes",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_event_disputes_RunnerUserId_CreatedAtUtc",
                schema: "event",
                table: "event_disputes",
                columns: new[] { "RunnerUserId", "CreatedAtUtc" });
        }
    }
}
