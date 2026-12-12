using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationDispatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notification_dispatches",
                schema: "event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispatch_key = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notification_type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    channel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    sent_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_dispatches", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notification_dispatches_dispatch_key",
                schema: "event",
                table: "notification_dispatches",
                column: "dispatch_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_dispatches_event_id",
                schema: "event",
                table: "notification_dispatches",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "IX_notification_dispatches_user_id",
                schema: "event",
                table: "notification_dispatches",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_dispatches",
                schema: "event");
        }
    }
}
