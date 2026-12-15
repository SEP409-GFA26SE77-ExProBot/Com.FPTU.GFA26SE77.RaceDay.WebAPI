using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Thêm khung thời gian áp dụng giá (EffectiveFromUtc / EffectiveToUtc) cho gói thời hạn và gói quy mô VĐV.
    /// Các gói hiện có để null (áp dụng không giới hạn thời gian).
    /// </summary>
    [DbContext(typeof(EventDbContext))]
    [Migration("20261208190000_AddPackageOptionEffectiveWindow")]
    public partial class AddPackageOptionEffectiveWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveFromUtc",
                schema: "event",
                table: "package_duration_options",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveToUtc",
                schema: "event",
                table: "package_duration_options",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveFromUtc",
                schema: "event",
                table: "package_capacity_options",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveToUtc",
                schema: "event",
                table: "package_capacity_options",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EffectiveFromUtc",
                schema: "event",
                table: "package_duration_options");

            migrationBuilder.DropColumn(
                name: "EffectiveToUtc",
                schema: "event",
                table: "package_duration_options");

            migrationBuilder.DropColumn(
                name: "EffectiveFromUtc",
                schema: "event",
                table: "package_capacity_options");

            migrationBuilder.DropColumn(
                name: "EffectiveToUtc",
                schema: "event",
                table: "package_capacity_options");
        }
    }
}
