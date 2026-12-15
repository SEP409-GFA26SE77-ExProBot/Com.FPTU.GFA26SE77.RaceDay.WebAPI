-- =============================================================================
-- RaceDay — seed CHỈ TÀI KHOẢN (PostgreSQL)
-- Chạy:  .\deploy\seed-accounts-only.ps1            (thêm vào DB hiện có)
--        .\deploy\seed-accounts-only.ps1 -ResetDatabase   (xoá sạch dữ liệu rồi seed)
-- Hoặc sau 01_create_schema.sql trên DB trống:
--   psql -U postgres -d postgres -v ON_ERROR_STOP=1 -f seed_accounts_only.sql
--
-- Mật khẩu MỌI tài khoản: MatKhau@123 (email đã xác thực, không cần OTP)
--   admin / admin@raceday.vn           — Admin
--   manager / manager@raceday.vn       — Manager
--   cuong.le / cuong.le@raceday.vn     — Organizer, CHƯA có giải nào
--   13 VĐV (role User): an.nguyen, binh.tran, dung.pham, hoa.le, khanh.vo, lan.pham,
--           minh.do, nga.bui, phuc.hoang, quynh.dao, son.ngo, tram.ly, uyen.mai
--
-- KHÔNG có: giải, cự ly, đăng ký, thanh toán, gói, promo, map, nhân sự
-- (coord/vol/photo và event.organizer_staff đều bỏ — nhân sự do Organizer tự tạo).
-- Dữ liệu tài khoản giống hệt 02_demo_data.sql (cùng user_id) nên chạy được nhiều lần
-- (ON CONFLICT DO NOTHING). -v reset=1 xoá dữ liệu mọi bảng (giữ __EFMigrationsHistory).
-- =============================================================================
\set ON_ERROR_STOP on

\if :{?reset}
SET client_min_messages = warning;
BEGIN;
DO $$
DECLARE
  r record;
BEGIN
  FOR r IN
    SELECT format('%I.%I', schemaname, tablename) AS fq
    FROM pg_tables
    WHERE schemaname IN ('iam', 'event', 'payment', 'finance', 'map', 'photo', 'device', 'audit', 'race_monitoring')
      AND tablename <> '__EFMigrationsHistory'
  LOOP
    EXECUTE 'TRUNCATE TABLE ' || r.fq || ' RESTART IDENTITY CASCADE';
  END LOOP;
END $$;
COMMIT;
RESET client_min_messages;
\endif

BEGIN;

INSERT INTO iam.roles (role_id, role_name, description) VALUES
('11111111-1111-1111-1111-111111111111', 'Admin', 'Quản trị hệ thống / tài khoản RaceDay'),
('22222222-2222-2222-2222-222222222222', 'User', 'Người dùng / vận động viên'),
('33333333-3333-3333-3333-333333333333', 'Organizer', 'Ban tổ chức sự kiện'),
('44444444-4444-4444-4444-444444444444', 'Race-staff', 'Nhân sự hiện trường (gộp Coordinator + Volunteer)'),
('55555555-5555-5555-5555-555555555555', 'Photographer', 'Nhiếp ảnh giải'),
('77777777-7777-7777-7777-777777777777', 'Manager', 'Duyệt giải + cấu hình gói / promo')
ON CONFLICT (role_id) DO NOTHING;

-- Admin + Manager + Organizer cuong.le + 13 VĐV (status=1 Active, email_verified=true)
INSERT INTO iam.users (
  user_id, email, username, role_id, password_hash, full_name, phone,
  date_of_birth, gender, status, email_verified, created_at, updated_at,
  must_change_password, id_number
) VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'admin@raceday.vn', 'admin', '11111111-1111-1111-1111-111111111111', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Văn Quản Trị', '0901000001', DATE '1990-01-15', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('dddddddd-dddd-dddd-dddd-dddddddddddd', 'cuong.le@raceday.vn', 'cuong.le', '33333333-3333-3333-3333-333333333333', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Hoàng Cường', '0904000004', DATE '1995-03-08', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'an.nguyen@raceday.vn', 'an.nguyen', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Văn An', '0902000002', DATE '1998-05-20', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'binh.tran@raceday.vn', 'binh.tran', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Văn Bình', '0903000003', DATE '1999-08-12', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'dung.pham@raceday.vn', 'dung.pham', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Minh Dũng', '0905000005', DATE '2000-11-25', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0001-4000-8000-000000000001', 'hoa.le@raceday.vn', 'hoa.le', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Thị Hoa', '0906000006', DATE '1997-03-08', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0002-4000-8000-000000000002', 'khanh.vo@raceday.vn', 'khanh.vo', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Võ Quốc Khánh', '0907000007', DATE '1996-07-19', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0003-4000-8000-000000000003', 'lan.pham@raceday.vn', 'lan.pham', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Ngọc Lan', '0908000008', DATE '2001-01-14', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0004-4000-8000-000000000004', 'minh.do@raceday.vn', 'minh.do', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đỗ Hoàng Minh', '0909000009', DATE '1995-09-30', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0005-4000-8000-000000000005', 'nga.bui@raceday.vn', 'nga.bui', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Bùi Thanh Nga', '0910000010', DATE '1998-12-02', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0006-4000-8000-000000000006', 'phuc.hoang@raceday.vn', 'phuc.hoang', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Hoàng Văn Phúc', '0911000011', DATE '1994-04-22', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0007-4000-8000-000000000007', 'quynh.dao@raceday.vn', 'quynh.dao', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đào Mỹ Quỳnh', '0912000012', DATE '1999-06-11', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0008-4000-8000-000000000008', 'son.ngo@raceday.vn', 'son.ngo', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Ngô Đức Sơn', '0913000013', DATE '1993-10-05', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0009-4000-8000-000000000009', 'tram.ly@raceday.vn', 'tram.ly', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lý Bảo Trâm', '0914000014', DATE '2002-02-28', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f1111111-0010-4000-8000-000000000010', 'uyen.mai@raceday.vn', 'uyen.mai', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Mai Khánh Uyên', '0915000015', DATE '2000-08-16', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL),
('f7777777-7777-4777-8777-777777777777', 'manager@raceday.vn', 'manager', '77777777-7777-7777-7777-777777777777', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Quản Lý Gói', '0907000099', DATE '1992-04-12', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, NULL)
ON CONFLICT (user_id) DO NOTHING;

-- Profiles (verification_status=2 Verified)
INSERT INTO iam.profiles (
  user_id, description, contact_email, contact_phone,
  verification_status, verified_at, verified_by, avatar_url
) VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Tài khoản quản trị RaceDay', 'admin@raceday.vn', '0901000001', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('dddddddd-dddd-dddd-dddd-dddddddddddd', 'Ban tổ chức (chưa có giải nào)', 'cuong.le@raceday.vn', '0904000004', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'VĐV seed — Nguyễn Văn An', 'an.nguyen@raceday.vn', '0902000002', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'VĐV seed — Trần Văn Bình', 'binh.tran@raceday.vn', '0903000003', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'VĐV seed — Phạm Minh Dũng', 'dung.pham@raceday.vn', '0905000005', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0001-4000-8000-000000000001', 'VĐV seed — Lê Thị Hoa', 'hoa.le@raceday.vn', '0906000006', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0002-4000-8000-000000000002', 'VĐV seed — Võ Quốc Khánh', 'khanh.vo@raceday.vn', '0907000007', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0003-4000-8000-000000000003', 'VĐV seed — Phạm Ngọc Lan', 'lan.pham@raceday.vn', '0908000008', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0004-4000-8000-000000000004', 'VĐV seed — Đỗ Hoàng Minh', 'minh.do@raceday.vn', '0909000009', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0005-4000-8000-000000000005', 'VĐV seed — Bùi Thanh Nga', 'nga.bui@raceday.vn', '0910000010', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0006-4000-8000-000000000006', 'VĐV seed — Hoàng Văn Phúc', 'phuc.hoang@raceday.vn', '0911000011', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0007-4000-8000-000000000007', 'VĐV seed — Đào Mỹ Quỳnh', 'quynh.dao@raceday.vn', '0912000012', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0008-4000-8000-000000000008', 'VĐV seed — Ngô Đức Sơn', 'son.ngo@raceday.vn', '0913000013', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0009-4000-8000-000000000009', 'VĐV seed — Lý Bảo Trâm', 'tram.ly@raceday.vn', '0914000014', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f1111111-0010-4000-8000-000000000010', 'VĐV seed — Mai Khánh Uyên', 'uyen.mai@raceday.vn', '0915000015', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL),
('f7777777-7777-4777-8777-777777777777', 'Manager duyệt giải / gói', 'manager@raceday.vn', '0907000099', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'system', NULL)
ON CONFLICT (user_id) DO NOTHING;

COMMIT;

-- Kiểm tra
SELECT r.role_name AS role, COUNT(u.user_id) AS users
FROM iam.roles r LEFT JOIN iam.users u ON u.role_id = r.role_id
GROUP BY r.role_name ORDER BY r.role_name;

SELECT 'events (phai = 0 neu DB trong)' AS k, COUNT(*)::text AS v FROM event.race_events
UNION ALL SELECT 'organizer_staff (phai = 0 neu DB trong)', COUNT(*)::text FROM event.organizer_staff;
