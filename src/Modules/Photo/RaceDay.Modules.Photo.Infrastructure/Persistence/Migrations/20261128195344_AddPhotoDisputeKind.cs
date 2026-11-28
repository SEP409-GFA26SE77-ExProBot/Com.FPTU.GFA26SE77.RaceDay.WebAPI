using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Photo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhotoDisputeKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "photo",
                table: "photo_disputes",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "WrongTag");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "photo",
                table: "photo_disputes");
        }
    }
}
