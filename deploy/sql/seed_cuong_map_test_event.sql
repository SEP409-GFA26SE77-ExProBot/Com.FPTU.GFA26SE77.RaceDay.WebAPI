-- Local fixture: một giải nháp của organizer cuong.le, chưa có cự ly (bạn tự thêm cự ly và vẽ bản đồ trong UserWeb).
-- Chạy sau deploy/clear-and-seed.ps1 (cần tài khoản cuong.le). Đăng nhập: cuong.le / MatKhau@123
--
--   psql -f seed_cuong_map_test_event.sql
--
-- Tạo giải "RaceDay Map Test" ngày 10/01/2027, 06:00 (giờ Việt Nam), trạng thái Draft (chưa gửi duyệt).
-- Chỉ giải Draft hoặc Rejected mới thêm/sửa cự ly được, nên không dùng PendingApproval.
-- Chưa có cự ly, bản đồ, checkpoint hay khung đăng ký.
-- Chạy lại: đưa giải về đúng trạng thái trên (tên, ngày giờ, Draft, bỏ khung đăng ký). Cự ly, bản đồ và checkpoint
-- đã có thì giữ nguyên, không xoá.
-- Event ID: 5aff0000-0000-4000-8000-000000000300
\set ON_ERROR_STOP on
BEGIN;

DO $check$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM iam.users WHERE username = 'cuong.le' AND status = 1) THEN
    RAISE EXCEPTION 'Thiếu tài khoản organizer cuong.le. Chạy deploy/clear-and-seed.ps1 trước.';
  END IF;
  IF EXISTS (SELECT 1 FROM event.race_events
      WHERE "Id" = '5aff0000-0000-4000-8000-000000000300'
        AND "OrganizerUserId" <> (SELECT user_id FROM iam.users WHERE username = 'cuong.le')) THEN
    RAISE EXCEPTION 'Event ID này đã thuộc organizer khác.';
  END IF;
END $check$;

-- EventDate/StartTime là giờ Việt Nam (wall-clock, không offset), như UserWeb lưu.
INSERT INTO event.race_events (
  "Id", "OrganizerUserId", "Name", "Tagline", "Location", coord_lat, coord_lng,
  "EventDate", "EndDate", "StartTime", "Status", org_name, org_email, org_phone,
  org_verified, "TotalRunnersCap", "TicketPricingJson", "MerchandiseJson",
  "RulesJson", "RewardsJson", "Description", "CreatedAtUtc", "UpdatedAtUtc"
)
SELECT '5aff0000-0000-4000-8000-000000000300', u.user_id,
  'RaceDay Map Test', 'Giải thử chỉnh sửa bản đồ',
  'Hồ Hoàn Kiếm, Hà Nội', 21.0285, 105.8542,
  DATE '2027-01-10', DATE '2027-01-10', TIME '06:00', 'Draft',
  'RaceDay Demo', 'cuong.le@raceday.vn', '0904000004', true, 50,
  '{"currency":"VND"}'::jsonb, '{}'::jsonb, '{}'::jsonb, '{}'::jsonb,
  'Dữ liệu local để thử thêm cự ly và chỉnh bản đồ.',
  now(), now()
FROM iam.users u
WHERE u.username = 'cuong.le'
ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "EventDate" = EXCLUDED."EventDate",
  "EndDate" = EXCLUDED."EndDate",
  "StartTime" = EXCLUDED."StartTime",
  "Status" = 'Draft',
  "RegistrationOpensAtUtc" = NULL,
  "RegistrationClosesAtUtc" = NULL,
  "SubmittedAtUtc" = NULL,
  "ReviewedAtUtc" = NULL,
  "RejectionReason" = NULL,
  "UpdatedAtUtc" = now();

COMMIT;

SELECT e."Id" AS event_id, e."Name", e."Status", e."EventDate", e."StartTime" AS start_vietnam, u.username AS organizer
FROM event.race_events e JOIN iam.users u ON u.user_id = e."OrganizerUserId"
WHERE e."Id" = '5aff0000-0000-4000-8000-000000000300';
