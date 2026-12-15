using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Nhân sự thuộc Organizer: bảng event.organizer_staff (1 email = 1 hồ sơ = 1 tài khoản, vai trò cố định);
    /// event_staff_members chỉ còn là phân công (OrganizerStaffId, bỏ FullName/Email/Phone).
    /// Chuyển dữ liệu cũ theo thứ tự đã chốt trong plan; chạy trong transaction của migration.
    /// Không xoá tài khoản IAM, không sửa bảng lịch sử.
    /// </summary>
    public partial class AddOrganizerStaff : Migration
    {
        /// <summary>«Giải chưa kết thúc» theo ngày Việt Nam, cùng công thức với code (RaceLocalTime.Today).</summary>
        private const string EventOpenSql =
            "r.\"Status\" <> 'Cancelled' AND COALESCE(r.\"EndDate\", r.\"EventDate\") >= (now() AT TIME ZONE 'Asia/Ho_Chi_Minh')::date";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Bảng hồ sơ (index tạo sau khi đổ dữ liệu), cột OrganizerStaffId tạm cho phép NULL.
            migrationBuilder.CreateTable(
                name: "organizer_staff",
                schema: "event",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Email = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    FullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ActivatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RemovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organizer_staff", x => x.Id);
                });

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizerStaffId",
                schema: "event",
                table: "event_staff_members",
                type: "uuid",
                nullable: true);

            // Tài khoản đang gắn với phân công cũ (bước 7 chỉ xét tập này).
            migrationBuilder.Sql("""
                CREATE TEMP TABLE old_staff_users AS
                SELECT DISTINCT "UserId" AS user_id
                FROM event.event_staff_members
                WHERE "UserId" IS NOT NULL;
                """);

            // 2. Chuẩn hoá vị trí: mỗi phân công tối đa 1 vị trí; StationId/StationLabel = phần tử đầu của StationsJson.
            migrationBuilder.Sql("""
                UPDATE event.event_staff_members
                SET "StationsJson" = jsonb_build_array("StationsJson" -> 0)
                WHERE jsonb_typeof("StationsJson") = 'array' AND jsonb_array_length("StationsJson") > 1;

                UPDATE event.event_staff_members
                SET "StationId" = NULLIF(btrim("StationsJson" -> 0 ->> 'stationId'), ''),
                    "StationLabel" = NULLIF(btrim("StationsJson" -> 0 ->> 'stationLabel'), '')
                WHERE jsonb_typeof("StationsJson") = 'array' AND jsonb_array_length("StationsJson") = 1;

                UPDATE event.event_staff_members
                SET "StationsJson" = jsonb_build_array(jsonb_build_object('stationId', btrim("StationId"), 'stationLabel', "StationLabel"))
                WHERE ("StationsJson" IS NULL OR jsonb_typeof("StationsJson") <> 'array' OR jsonb_array_length("StationsJson") = 0)
                  AND NULLIF(btrim("StationId"), '') IS NOT NULL;

                UPDATE event.event_staff_members
                SET "StationsJson" = '[]'::jsonb, "StationId" = NULL, "StationLabel" = NULL
                WHERE ("StationsJson" IS NULL OR jsonb_typeof("StationsJson") <> 'array' OR jsonb_array_length("StationsJson") = 0)
                  AND NULLIF(btrim("StationId"), '') IS NULL;
                """);

            // Phân công trỏ tới giải không còn tồn tại thì không xác định được Organizer: bỏ.
            migrationBuilder.Sql("""
                DELETE FROM event.event_staff_members m
                WHERE NOT EXISTS (SELECT 1 FROM event.race_events r WHERE r."Id" = m."EventId");
                """);

            // 3. Gom dòng cũ thành hồ sơ. Đơn vị = (Organizer, lower(email), Role); email tự sinh thì mỗi dòng một đơn vị.
            migrationBuilder.Sql($"""
                CREATE TEMP TABLE staff_rows AS
                SELECT m."Id" AS member_id,
                       r."OrganizerUserId" AS organizer_id,
                       lower(btrim(m."Email")) AS email,
                       m."Role" AS role,
                       m."Status" AS status,
                       m."UserId" AS user_id,
                       m."FullName" AS full_name,
                       m."Phone" AS phone,
                       m."CreatedAtUtc" AS created_at,
                       m."UpdatedAtUtc" AS updated_at,
                       ({EventOpenSql}) AS event_open,
                       CASE
                           WHEN btrim(m."Email") = '' OR lower(btrim(m."Email")) LIKE '%@staff.raceday.local'
                               THEN m."Id"::text
                           ELSE r."OrganizerUserId"::text || '|' || lower(btrim(m."Email")) || '|' || m."Role"
                       END AS unit_key
                FROM event.event_staff_members m
                JOIN event.race_events r ON r."Id" = m."EventId";

                CREATE TEMP TABLE staff_units AS
                SELECT unit_key,
                       gen_random_uuid() AS profile_id,
                       (array_agg(organizer_id))[1] AS organizer_id,
                       (array_agg(email))[1] AS email,
                       (array_agg(role))[1] AS role,
                       max(updated_at) AS last_activity,
                       min(created_at) AS created_at,
                       -- Tài khoản: dòng chưa Revoked mới nhất ở giải chưa kết thúc, không có thì dòng mới nhất có UserId.
                       (array_agg(user_id ORDER BY (status <> 'Revoked' AND event_open) DESC, updated_at DESC)
                           FILTER (WHERE user_id IS NOT NULL))[1] AS user_id,
                       (array_agg(full_name ORDER BY updated_at DESC))[1] AS full_name,
                       (array_agg(phone ORDER BY updated_at DESC))[1] AS phone,
                       NULL::text AS final_email,
                       NULL::boolean AS keeps_email
                FROM staff_rows
                GROUP BY unit_key;

                -- Cùng email ở nhiều đơn vị (khác Role hoặc khác Organizer): đơn vị có phân công mới nhất giữ email,
                -- các đơn vị còn lại nhận email conflict.* ngay tại bước này.
                WITH ranked AS (
                    SELECT unit_key,
                           row_number() OVER (PARTITION BY email ORDER BY last_activity DESC, unit_key) AS rn
                    FROM staff_units
                    WHERE email <> ''
                )
                UPDATE staff_units u
                SET keeps_email = (r.rn = 1),
                    final_email = CASE
                        WHEN r.rn = 1 THEN u.email
                        ELSE 'conflict.' || replace(u.profile_id::text, '-', '') || '@staff.raceday.local'
                    END
                FROM ranked r
                WHERE r.unit_key = u.unit_key;

                UPDATE staff_units
                SET keeps_email = true,
                    final_email = 'local.' || replace(profile_id::text, '-', '') || '@staff.raceday.local'
                WHERE final_email IS NULL;

                -- Một tài khoản được nhiều đơn vị chọn: đơn vị giữ email nhận tài khoản, đơn vị kia để NULL («Cấp tài khoản»).
                WITH ranked AS (
                    SELECT unit_key,
                           row_number() OVER (PARTITION BY user_id ORDER BY keeps_email DESC, last_activity DESC, unit_key) AS rn
                    FROM staff_units
                    WHERE user_id IS NOT NULL
                )
                UPDATE staff_units u
                SET user_id = NULL
                FROM ranked r
                WHERE r.unit_key = u.unit_key AND r.rn > 1;

                INSERT INTO event.organizer_staff
                    ("Id", "OrganizerUserId", "UserId", "Email", "Role", "Status", "FullName", "Phone",
                     "ActivatedAtUtc", "RemovedAtUtc", "CreatedAtUtc", "UpdatedAtUtc")
                SELECT u.profile_id,
                       u.organizer_id,
                       u.user_id,
                       u.final_email,
                       u.role,
                       CASE WHEN a.activated_at IS NOT NULL THEN 'Active' ELSE 'Invited' END,
                       left(COALESCE(NULLIF(btrim(u.full_name), ''), 'Nhân sự'), 100),
                       left(NULLIF(btrim(u.phone), ''), 30),
                       a.activated_at,
                       NULL,
                       u.created_at,
                       now()
                FROM staff_units u
                LEFT JOIN LATERAL (
                    -- Phân công Active với đúng tài khoản đã chọn = tài khoản từng đăng nhập (mốc gần đúng).
                    SELECT min(sr.updated_at) AS activated_at
                    FROM staff_rows sr
                    WHERE sr.unit_key = u.unit_key
                      AND u.user_id IS NOT NULL
                      AND sr.user_id = u.user_id
                      AND sr.status = 'Active'
                ) a ON true;
                """);

            // 5. Trỏ mọi phân công tới hồ sơ của đơn vị (kể cả đơn vị nhận email conflict.*).
            migrationBuilder.Sql("""
                UPDATE event.event_staff_members m
                SET "OrganizerStaffId" = u.profile_id
                FROM staff_rows r
                JOIN staff_units u ON u.unit_key = r.unit_key
                WHERE r.member_id = m."Id";
                """);

            // 6. Giải chưa kết thúc và chưa huỷ: UserId của phân công = UserId của hồ sơ (kể cả NULL).
            //    Giải đã qua giữ UserId cũ (RaceStatusChangeRepository lấy tên người thao tác theo (EventId, UserId)).
            migrationBuilder.Sql("""
                UPDATE event.event_staff_members m
                SET "UserId" = p."UserId"
                FROM event.organizer_staff p, staff_rows r
                WHERE p."Id" = m."OrganizerStaffId"
                  AND r.member_id = m."Id"
                  AND r.event_open
                  AND m."UserId" IS DISTINCT FROM p."UserId";
                """);

            // 7. Khoá tài khoản staff thừa: chỉ tài khoản từng gắn phân công (old_staff_users), mang vai trò staff,
            //    và không còn hồ sơ nào dùng. Không bao giờ khoá Runner/Organizer/Admin/Manager.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('iam.users') IS NOT NULL AND to_regclass('iam.roles') IS NOT NULL THEN
                        UPDATE iam.users u
                        SET status = 0, updated_at = now()
                        WHERE u.user_id IN (SELECT user_id FROM old_staff_users)
                          AND u.user_id NOT IN (SELECT "UserId" FROM event.organizer_staff WHERE "UserId" IS NOT NULL)
                          AND u.status <> 0
                          AND u.role_id IN (
                              SELECT role_id FROM iam.roles
                              WHERE lower(role_name) IN ('race-staff', 'photographer', 'coordinator', 'volunteer'));
                    END IF;
                END $$;
                """);

            // 8. Khử trùng trong cùng giải: giữ dòng mới nhất, Revoke phần còn lại (trước khi tạo unique index).
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT "Id",
                           row_number() OVER (PARTITION BY "EventId", "OrganizerStaffId" ORDER BY "UpdatedAtUtc" DESC, "Id") AS rn
                    FROM event.event_staff_members
                    WHERE "Status" <> 'Revoked'
                )
                UPDATE event.event_staff_members m
                SET "Status" = 'Revoked', "UpdatedAtUtc" = now()
                FROM ranked r
                WHERE r."Id" = m."Id" AND r.rn > 1;

                DROP TABLE staff_units;
                DROP TABLE staff_rows;
                DROP TABLE old_staff_users;
                """);

            // 9. Ràng buộc cuối: NOT NULL, FK, index mới, bỏ cột và index cũ.
            migrationBuilder.AlterColumn<Guid>(
                name: "OrganizerStaffId",
                schema: "event",
                table: "event_staff_members",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "IX_event_staff_members_EventId_Role_Email",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropColumn(
                name: "Email",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropColumn(
                name: "FullName",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropColumn(
                name: "Phone",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.CreateIndex(
                name: "IX_event_staff_members_EventId_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members",
                columns: new[] { "EventId", "OrganizerStaffId" },
                unique: true,
                filter: "\"Status\" <> 'Revoked'");

            migrationBuilder.CreateIndex(
                name: "IX_event_staff_members_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members",
                column: "OrganizerStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_event_staff_members_UserId",
                schema: "event",
                table: "event_staff_members",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_organizer_staff_Email",
                schema: "event",
                table: "organizer_staff",
                column: "Email",
                unique: true,
                filter: "\"Status\" <> 'Removed'");

            migrationBuilder.CreateIndex(
                name: "IX_organizer_staff_OrganizerUserId_Status",
                schema: "event",
                table: "organizer_staff",
                columns: new[] { "OrganizerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_organizer_staff_UserId",
                schema: "event",
                table: "organizer_staff",
                column: "UserId",
                unique: true,
                filter: "\"UserId\" IS NOT NULL AND \"Status\" <> 'Removed'");

            migrationBuilder.AddForeignKey(
                name: "FK_event_staff_members_organizer_staff_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members",
                column: "OrganizerStaffId",
                principalSchema: "event",
                principalTable: "organizer_staff",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <summary>
        /// Đổ lại tên, email, SĐT từ hồ sơ vào phân công. Không hoàn lại được việc gộp tài khoản (bước 6–7)
        /// và cắt vị trí photographer (bước 2). Phân công trùng (EventId, Role, Email) chưa Revoked chỉ giữ một dòng.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_event_staff_members_organizer_staff_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropIndex(
                name: "IX_event_staff_members_EventId_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropIndex(
                name: "IX_event_staff_members_OrganizerStaffId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropIndex(
                name: "IX_event_staff_members_UserId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.AddColumn<string>(
                name: "Email",
                schema: "event",
                table: "event_staff_members",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "FullName",
                schema: "event",
                table: "event_staff_members",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                schema: "event",
                table: "event_staff_members",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE event.event_staff_members m
                SET "Email" = p."Email", "FullName" = p."FullName", "Phone" = p."Phone"
                FROM event.organizer_staff p
                WHERE p."Id" = m."OrganizerStaffId";

                WITH ranked AS (
                    SELECT "Id",
                           row_number() OVER (PARTITION BY "EventId", "Role", "Email" ORDER BY "UpdatedAtUtc" DESC, "Id") AS rn
                    FROM event.event_staff_members
                    WHERE "Status" <> 'Revoked'
                )
                UPDATE event.event_staff_members m
                SET "Status" = 'Revoked'
                FROM ranked r
                WHERE r."Id" = m."Id" AND r.rn > 1;
                """);

            migrationBuilder.DropColumn(
                name: "OrganizerStaffId",
                schema: "event",
                table: "event_staff_members");

            migrationBuilder.DropTable(
                name: "organizer_staff",
                schema: "event");

            migrationBuilder.CreateIndex(
                name: "IX_event_staff_members_EventId_Role_Email",
                schema: "event",
                table: "event_staff_members",
                columns: new[] { "EventId", "Role", "Email" },
                unique: true,
                filter: "\"Status\" <> 'Revoked'");
        }
    }
}
