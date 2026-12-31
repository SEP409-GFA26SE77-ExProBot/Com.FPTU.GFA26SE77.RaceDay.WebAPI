using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

#nullable disable

namespace RaceDay.Modules.Event.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Tạo event_checkpoints cho cự ly đã có bản đồ mà chưa có dòng nào (bản đồ lưu trước khi có EventCheckpointSync,
    /// hoặc nạp bằng seed). Trước đây trang bản đồ tự lưu lại mỗi lần mở nên các dòng này tự có; nay bản đồ khoá
    /// sau khi gửi duyệt nên phải tạo sẵn một lần. Cách đổi loại checkpoint giống RaceEventDtoMapper.ParseCheckpointType.
    /// </summary>
    [DbContext(typeof(EventDbContext))]
    [Migration("20261230214500_AddCheckpointsFromSavedCourses")]
    public partial class AddCheckpointsFromSavedCourses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DB mới: module Event migrate trước Map nên chưa có bảng race_courses, và cũng chưa có bản đồ nào.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('map.race_courses') IS NULL THEN
                        RETURN;
                    END IF;

                    INSERT INTO event.event_checkpoints
                        ("Id", "DistanceId", "ExternalId", "Name", "Km", "Lat", "Lng", "Type", "Cutoff", "SortOrder")
                    SELECT gen_random_uuid(), c."DistanceId", btrim(cp.item->>'id'), btrim(cp.item->>'name'),
                        (cp.item->>'km')::double precision, (cp.item->>'lat')::double precision, (cp.item->>'lng')::double precision,
                        CASE cp.item->>'type'
                            WHEN 'start' THEN 'Start' WHEN 'finish' THEN 'Finish' WHEN 'water' THEN 'Water'
                            WHEN 'medical' THEN 'Medical' WHEN 'cutoff' THEN 'Cutoff' ELSE 'Aid' END,
                        NULLIF(btrim(cp.item->>'cutoff'), ''), cp.n - 1
                    FROM map.race_courses AS c
                    JOIN event.event_distances AS d ON d."Id" = c."DistanceId"
                    CROSS JOIN LATERAL jsonb_array_elements(
                        CASE WHEN jsonb_typeof(c."CourseJson"->'checkpoints') = 'array'
                            THEN c."CourseJson"->'checkpoints' ELSE '[]'::jsonb END) WITH ORDINALITY AS cp(item, n)
                    WHERE btrim(COALESCE(cp.item->>'id', '')) <> ''
                      AND NOT EXISTS (SELECT 1 FROM event.event_checkpoints AS e WHERE e."DistanceId" = c."DistanceId");
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Chỉ bổ sung dữ liệu, các dòng này có thể đã có lượt qua checkpoint nên không xoá.
        }
    }
}
