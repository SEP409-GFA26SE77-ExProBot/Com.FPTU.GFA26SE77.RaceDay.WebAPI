using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Iam.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIdentityPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "identity_photos",
                schema: "iam",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_guardian_document = table.Column<bool>(type: "boolean", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    qr_id_number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    qr_full_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    qr_date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    qr_gender = table.Column<short>(type: "smallint", nullable: true),
                    consent_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    consent_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    uploaded_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_photos", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_identity_photos_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "iam",
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "identity_photos",
                schema: "iam");
        }
    }
}
