-- Đổi giờ xuất phát của giải "RaceDay Map Test" (seed_cuong_map_test_event.sql). Không đụng tới bản đồ.
-- Giờ là giờ Việt Nam (wall-clock). Giữ nguyên khoảng thời gian từ giờ xuất phát đến giờ đóng (EndAt) của cự ly.
--
--   9:00 sáng hôm nay, giờ Việt Nam (mặc định):
--     psql -f retime_cuong_map_test_event.sql
--   Sau 90 phút kể từ bây giờ:
--     psql -v start_in_minutes=90 -f retime_cuong_map_test_event.sql
--   Giờ cụ thể (giờ Việt Nam):
--     psql -v start_at=2027-01-10T06:00 -f retime_cuong_map_test_event.sql
--   Giải khác:
--     psql -v event_id=<id> -f retime_cuong_map_test_event.sql
-- Thứ tự ưu tiên: start_at, rồi start_in_minutes, rồi mặc định 9:00 hôm nay.
-- Check-in và cảnh báo rời vùng mở trước giờ xuất phát 1 giờ.
\set ON_ERROR_STOP on
\if :{?event_id}
\else
  \set event_id '5aff0000-0000-4000-8000-000000000300'
\endif
\if :{?start_in_minutes}
\else
  \set start_in_minutes ''
\endif
\if :{?start_at}
\else
  \set start_at ''
\endif

BEGIN;

CREATE TEMP TABLE new_start ON COMMIT DROP AS
SELECT CASE WHEN :'start_at' <> ''
            THEN date_trunc('minute', :'start_at'::timestamp)
            WHEN :'start_in_minutes' <> ''
            THEN date_trunc('minute', now() AT TIME ZONE 'Asia/Ho_Chi_Minh' + make_interval(mins => (:'start_in_minutes')::int))
            ELSE date_trunc('day', now() AT TIME ZONE 'Asia/Ho_Chi_Minh') + interval '9 hours' END AS starts_local;

SELECT set_config('raceday.retime_event', :'event_id', true);
DO $check$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM event.race_events WHERE "Id" = current_setting('raceday.retime_event')::uuid) THEN
    RAISE EXCEPTION 'Không tìm thấy giải %. Chạy seed_cuong_map_test_event.sql trước.', current_setting('raceday.retime_event');
  END IF;
END $check$;

-- Cự ly trước: giữ độ dài khoảng StartAt → EndAt (nếu có).
UPDATE event.event_distances d
SET "EndAt" = CASE WHEN d."EndAt" IS NOT NULL AND d."EndAt" > d."StartAt"
                   THEN (n.starts_local::time + (d."EndAt" - d."StartAt"))::time END,
    "StartAt" = n.starts_local::time
FROM new_start n
WHERE d."EventId" = :'event_id'::uuid;

UPDATE event.race_events e
SET "EventDate" = n.starts_local::date,
    "EndDate" = n.starts_local::date,
    "StartTime" = n.starts_local::time,
    "UpdatedAtUtc" = now()
FROM new_start n
WHERE e."Id" = :'event_id'::uuid;

COMMIT;

SELECT e."Name", e."Status", e."EventDate", e."StartTime" AS start_vietnam,
       (e."EventDate" + e."StartTime") AT TIME ZONE 'Asia/Ho_Chi_Minh' - interval '1 hour' AS checkin_opens_utc
FROM event.race_events e WHERE e."Id" = :'event_id'::uuid;
SELECT "Name", "StartAt", "EndAt" FROM event.event_distances WHERE "EventId" = :'event_id'::uuid;
