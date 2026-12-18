-- =============================================================================
-- RaceDay — seed tài khoản + cấu hình, KHÔNG có giải và nhân sự (PostgreSQL)
-- Chạy:  .\deploy\seed-accounts-only.ps1                    (XOÁ SẠCH dữ liệu cũ rồi seed)
--        .\deploy\seed-accounts-only.ps1 -KeepExistingData  (giữ dữ liệu cũ, chỉ thêm phần thiếu)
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
-- Có thêm: giá gói theo thời hạn (8), phụ phí sức chứa (9), promo RACEDAY10/20/50/99.
-- KHÔNG có: giải, cự ly, đăng ký, thanh toán, gói đã mua, map, nhân sự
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

-- Cấu hình hệ thống (giống 02_demo_data.sql): giá gói theo thời hạn, phụ phí sức chứa, promo
-- Package duration options
INSERT INTO event.package_duration_options
  ("Id","Name","Months","Price","Status","SortOrder","CreatedAtUtc","UpdatedAtUtc") VALUES
('ada957a8-1f73-4147-989e-310f5446cc82', '1 tháng', 1, 1000000.0, 'Active', 1, TIMESTAMPTZ '2026-10-12T13:51:26.144403+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.144403+00:00'),
('51b10797-73c0-410b-9e18-aef9df8d35ac', '2 tháng', 2, 1800000.0, 'Active', 2, TIMESTAMPTZ '2026-10-12T13:51:26.19048+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.19048+00:00'),
('bc73c454-2b98-41df-96bc-7cccc6c2e3c7', '3 tháng', 3, 2500000.0, 'Active', 3, TIMESTAMPTZ '2026-10-12T13:51:26.191197+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.191197+00:00'),
('4b4db9fe-7419-474e-875a-98614c002400', '5 tháng', 5, 3800000.0, 'Active', 5, TIMESTAMPTZ '2026-10-12T13:51:26.191264+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.191264+00:00'),
('28ebc12e-876f-439e-80cc-e670f763477f', '6 tháng', 6, 4500000.0, 'Active', 6, TIMESTAMPTZ '2026-10-12T13:51:26.191362+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.191362+00:00'),
('0345f308-cb4f-43c2-8e32-ea9ab6bffdd9', '8 tháng', 8, 5500000.0, 'Active', 8, TIMESTAMPTZ '2026-10-12T13:51:26.191411+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.191411+00:00'),
('d3ce8ca1-70ca-41b1-981f-409e613aaf08', '10 tháng', 10, 6500000.0, 'Active', 10, TIMESTAMPTZ '2026-10-12T13:51:26.191456+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.191456+00:00'),
('dd25d2f6-420e-48c5-b525-6fb3055cf17e', '12 tháng', 12, 7500000.0, 'Active', 12, TIMESTAMPTZ '2026-10-12T13:51:26.191489+00:00', TIMESTAMPTZ '2026-10-20T16:13:36.459398+00:00')
ON CONFLICT ("Id") DO NOTHING;

-- Package capacity options
INSERT INTO event.package_capacity_options
  ("Id","Name","MaxParticipants","AddOnFee","Status","SortOrder","CreatedAtUtc","UpdatedAtUtc") VALUES
('2ec7f3ac-eb85-4e07-bbf8-05d72a7367f8', '20 VĐV', 20, 0.0, 'Active', 20, TIMESTAMPTZ '2026-10-12T13:51:26.196036+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.196036+00:00'),
('9153c684-c184-46a2-918c-607cee121414', '50 VĐV', 50, 200000.0, 'Active', 50, TIMESTAMPTZ '2026-10-12T13:51:26.204701+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204701+00:00'),
('512b0191-efba-4ed5-9d1d-e5238443c4c7', '100 VĐV', 100, 500000.0, 'Active', 100, TIMESTAMPTZ '2026-10-12T13:51:26.2048+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.2048+00:00'),
('19e00886-12e0-47c1-ad3f-9ed724999b5c', '200 VĐV', 200, 1200000.0, 'Active', 200, TIMESTAMPTZ '2026-10-12T13:51:26.204853+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204853+00:00'),
('e82413c7-a440-45b0-9c0c-5d1f81b96aea', '300 VĐV', 300, 2000000.0, 'Active', 300, TIMESTAMPTZ '2026-10-12T13:51:26.204882+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204882+00:00'),
('a18d75ca-597f-4701-8e23-54db67d68024', '500 VĐV', 500, 3500000.0, 'Active', 500, TIMESTAMPTZ '2026-10-12T13:51:26.204896+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204896+00:00'),
('b31a2860-81fc-461d-8b42-e8bd4b07750e', '800 VĐV', 800, 5500000.0, 'Active', 800, TIMESTAMPTZ '2026-10-12T13:51:26.204912+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204912+00:00'),
('3c5d0621-c0fc-4bfe-85f3-3f13f70531eb', '1.000 VĐV', 1000, 7000000.0, 'Active', 1000, TIMESTAMPTZ '2026-10-12T13:51:26.204926+00:00', TIMESTAMPTZ '2026-10-12T13:51:26.204926+00:00'),
('6e07397d-d910-42a3-a047-1f3ffe6ffa8f', '2.000 VĐV', 2000, 13000000.0, 'Active', 2000, TIMESTAMPTZ '2026-10-12T13:51:26.204939+00:00', TIMESTAMPTZ '2026-10-20T16:14:25.180563+00:00')
ON CONFLICT ("Id") DO NOTHING;

-- Promo codes (UsedCount reset)
INSERT INTO event.promo_codes
  ("Id","Code","PercentOff","Status","ExpiresAtUtc","MaxRedemptions","UsedCount","CreatedAtUtc","UpdatedAtUtc") VALUES
('39a2edc2-bc6b-4ea2-9e79-99e202301c1d', 'RACEDAY10', 0.1, 'Active', TIMESTAMPTZ '2028-10-12T13:13:33.323555+00:00', NULL, 0, TIMESTAMPTZ '2026-10-12T13:13:33.323834+00:00', TIMESTAMPTZ '2026-10-12T13:13:33.323834+00:00'),
('71e90dc4-0e07-4b99-b39c-44778b2928ae', 'RACEDAY20', 0.2, 'Active', TIMESTAMPTZ '2028-10-12T13:13:33.323555+00:00', NULL, 0, TIMESTAMPTZ '2026-10-12T13:13:33.324094+00:00', TIMESTAMPTZ '2026-10-20T16:11:23.157309+00:00'),
('e07db95f-b565-4c0c-b7e1-d260590faa50', 'RACEDAY50', 0.5, 'Active', TIMESTAMPTZ '2028-10-14T04:51:57.92703+00:00', NULL, 0, TIMESTAMPTZ '2026-10-14T04:51:57.92703+00:00', TIMESTAMPTZ '2026-10-20T17:10:56.853386+00:00'),
('892d8b32-a448-4330-ba84-f4bdfdf1253c', 'RACEDAY99', 0.99, 'Active', TIMESTAMPTZ '2028-10-14T04:51:57.92703+00:00', 10, 0, TIMESTAMPTZ '2026-10-14T04:51:57.92703+00:00', TIMESTAMPTZ '2026-10-20T16:11:38.030842+00:00')
ON CONFLICT ("Id") DO NOTHING;

COMMIT;

-- Kiểm tra
SELECT r.role_name AS role, COUNT(u.user_id) AS users
FROM iam.roles r LEFT JOIN iam.users u ON u.role_id = r.role_id
GROUP BY r.role_name ORDER BY r.role_name;

SELECT 'events (phai = 0 neu DB trong)' AS k, COUNT(*)::text AS v FROM event.race_events
UNION ALL SELECT 'package_duration_options', COUNT(*)::text FROM event.package_duration_options
UNION ALL SELECT 'package_capacity_options', COUNT(*)::text FROM event.package_capacity_options
UNION ALL SELECT 'promo_codes', COUNT(*)::text FROM event.promo_codes
UNION ALL SELECT 'organizer_staff (phai = 0 neu DB trong)', COUNT(*)::text FROM event.organizer_staff;
