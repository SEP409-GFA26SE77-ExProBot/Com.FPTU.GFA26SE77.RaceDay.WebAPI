-- =============================================================================
-- RaceDay Capstone Defense Demo Seed (Additive & Idempotent)
-- Password cho tat ca tai khoan: MatKhau@123 (email_verified=true, status=1)
-- Bao gom:
--   1) Giai 1 (Hom nay 2026-12-09): RaceDay Sai Gon Riverside Marathon 2026
--      -> 33 VDV da tra tien (40,300,000 VND gross -> 36,270,000 net),
--         10tr Payout Pending cho Manager duyet, con 26.27tr cho BTC rut,
--         du Map/Checkpoints, Staff Active (Start/CP/Finish/Broom/Float/Photo),
--         KitPickup dang mo, CheckpointScan, CutoffWarning, SOS Open, Photos/OCR.
--   2) Giai 2 (Da hoan thanh 2026-11-29): RaceDay Da Lat Heritage Marathon 2026
--      -> 35 VDV Paid + 1 Refunded (48,900,000 VND gross -> 42,910,000 net),
--         1 Payout da giai ngan (12,873,000 VND) + con 30,037,000 VND cho BTC rut,
--         1 Refund Requested (1,600,000) cho Admin/Manager duyet,
--         Doi soat PayOS 100% can khop, 4 cu ly ResultsPublished=true,
--         Bang xep hang + Chung nhan + Trao giai du 4 trang thai + Anh BIB + Khieu nai.
--   3) Giai 3, 4, 5 (RegistrationOpen): Saigon Night Run 2027, Hanoi West Lake HM 2027,
--         Da Nang Coastal Marathon 2027 -> Lam phong phu danh sach giai /events & Trang chu.
--   4) Cap nhat Giai 7 (PendingApproval - RaceDay Trail Draft 2027) du dieu kien Manager duyet.
-- =============================================================================
\set ON_ERROR_STOP on
BEGIN;

-- 1. Roles (dam bao du 6 roles)
INSERT INTO iam.roles (role_id, role_name, description) VALUES
('11111111-1111-1111-1111-111111111111', 'Admin', 'Quản trị hệ thống / tài khoản RaceDay'),
('22222222-2222-2222-2222-222222222222', 'User', 'Người dùng / vận động viên'),
('33333333-3333-3333-3333-333333333333', 'Organizer', 'Ban tổ chức sự kiện'),
('44444444-4444-4444-4444-444444444444', 'Race-staff', 'Nhân sự hiện trường (gộp Coordinator + Volunteer)'),
('55555555-5555-5555-5555-555555555555', 'Photographer', 'Nhiếp ảnh giải'),
('77777777-7777-7777-7777-777777777777', 'Manager', 'Duyệt giải + cấu hình gói / promo')
ON CONFLICT (role_id) DO NOTHING;

-- 2. Users (bo sung Organizer thu 2, coord3/4, va 23 runners runner14..runner36)
INSERT INTO iam.users (
  user_id, email, username, role_id, password_hash, full_name, phone,
  date_of_birth, gender, status, email_verified, created_at, updated_at,
  must_change_password, id_number
) VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'admin@raceday.vn', 'admin', '11111111-1111-1111-1111-111111111111', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Văn Quản Trị', '0901000001', DATE '1990-01-15', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079282622326'),
('f7777777-7777-4777-8777-777777777777', 'manager@raceday.vn', 'manager', '77777777-7777-7777-7777-777777777777', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Quản Lý Gói', '0907000099', DATE '1992-04-12', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079196672953'),
('dddddddd-dddd-dddd-dddd-dddddddddddd', 'cuong.le@raceday.vn', 'cuong.le', '33333333-3333-3333-3333-333333333333', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Hoàng Cường', '0904000004', DATE '1995-03-08', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079973399602'),
('d0000002-0000-4000-8000-000000000001', 'btc.saigon@raceday.vn', 'btc.saigon', '33333333-3333-3333-3333-333333333333', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Saigon Endurance Sports', '0909888777', DATE '1991-06-20', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079806139122'),
('a1444444-0001-4000-8000-000000000001', 'coord1@raceday.vn', 'coord1', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Điều Phối Một', '0911000001', DATE '1994-02-10', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079086310713'),
('a1444444-0002-4000-8000-000000000002', 'coord2@raceday.vn', 'coord2', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Điều Phối Hai', '0911000002', DATE '1993-06-18', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079652622467'),
('a1444444-0003-4000-8000-000000000003', 'coord3@raceday.vn', 'coord3', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Điều Phối Ba', '0911000003', DATE '1995-04-12', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079930878485'),
('a1444444-0004-4000-8000-000000000004', 'coord4@raceday.vn', 'coord4', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Điều Phối Bốn', '0911000004', DATE '1992-09-21', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079819281334'),
('a1666666-0001-4000-8000-000000000001', 'vol1@raceday.vn', 'vol1', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Ngô Tình Nguyện Một', '0913000001', DATE '2001-03-12', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079020785872'),
('a1666666-0002-4000-8000-000000000002', 'vol2@raceday.vn', 'vol2', '44444444-4444-4444-4444-444444444444', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đỗ Tình Nguyện Hai', '0913000002', DATE '2000-05-09', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079755292522'),
('a1555555-0001-4000-8000-000000000001', 'photo1@raceday.vn', 'photo1', '55555555-5555-5555-5555-555555555555', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Hoàng Ảnh Một', '0912000001', DATE '1995-04-08', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079426716261'),
('a1555555-0002-4000-8000-000000000002', 'photo2@raceday.vn', 'photo2', '55555555-5555-5555-5555-555555555555', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Vũ Ảnh Hai', '0912000002', DATE '1997-07-14', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079162370015'),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'an.nguyen@raceday.vn', 'an.nguyen', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Văn An', '0902000002', DATE '1998-05-20', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079532978362'),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'binh.tran@raceday.vn', 'binh.tran', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Văn Bình', '0903000003', DATE '1999-08-12', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079133045434'),
('eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'dung.pham@raceday.vn', 'dung.pham', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Minh Dũng', '0905000005', DATE '2000-11-25', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079517038538'),
('f1111111-0001-4000-8000-000000000001', 'hoa.le@raceday.vn', 'hoa.le', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Thị Hoa', '0906000006', DATE '1997-03-08', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079199132920'),
('f1111111-0002-4000-8000-000000000002', 'khanh.vo@raceday.vn', 'khanh.vo', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Võ Quốc Khánh', '0907000007', DATE '1996-07-19', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079715719786'),
('f1111111-0003-4000-8000-000000000003', 'lan.pham@raceday.vn', 'lan.pham', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Ngọc Lan', '0908000008', DATE '2001-01-14', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079786846084'),
('f1111111-0004-4000-8000-000000000004', 'minh.do@raceday.vn', 'minh.do', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đỗ Hoàng Minh', '0909000009', DATE '1995-09-30', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079848181641'),
('f1111111-0005-4000-8000-000000000005', 'nga.bui@raceday.vn', 'nga.bui', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Bùi Thanh Nga', '0910000010', DATE '1998-12-02', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079598247125'),
('f1111111-0006-4000-8000-000000000006', 'phuc.hoang@raceday.vn', 'phuc.hoang', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Hoàng Văn Phúc', '0911000011', DATE '1994-04-22', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079982166404'),
('f1111111-0007-4000-8000-000000000007', 'quynh.dao@raceday.vn', 'quynh.dao', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đào Mỹ Quỳnh', '0912000012', DATE '1999-06-11', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079851407436'),
('f1111111-0008-4000-8000-000000000008', 'son.ngo@raceday.vn', 'son.ngo', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Ngô Đức Sơn', '0913000013', DATE '1993-10-05', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079784274661'),
('f1111111-0009-4000-8000-000000000009', 'tram.ly@raceday.vn', 'tram.ly', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lý Bảo Trâm', '0914000014', DATE '2002-02-28', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079096984182'),
('f1111111-0010-4000-8000-000000000010', 'uyen.mai@raceday.vn', 'uyen.mai', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Mai Khánh Uyên', '0915000015', DATE '2000-08-16', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079459482052'),
('f1111111-0014-4000-8000-000000000014', 'runner14@raceday.vn', 'runner14', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Vũ Gia Bảo', '0916000014', DATE '1992-03-15', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079644465926'),
('f1111111-0015-4000-8000-000000000015', 'runner15@raceday.vn', 'runner15', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Thảo Vy', '0916000015', DATE '1993-04-16', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079935857040'),
('f1111111-0016-4000-8000-000000000016', 'runner16@raceday.vn', 'runner16', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trần Quốc Trung', '0916000016', DATE '1994-05-17', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079938896938'),
('f1111111-0017-4000-8000-000000000017', 'runner17@raceday.vn', 'runner17', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lê Minh Thư', '0916000017', DATE '1995-06-18', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079076941500'),
('f1111111-0018-4000-8000-000000000018', 'runner18@raceday.vn', 'runner18', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phạm Tuấn Kiệt', '0916000018', DATE '1996-07-19', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079485720365'),
('f1111111-0019-4000-8000-000000000019', 'runner19@raceday.vn', 'runner19', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Hoàng Diệu Linh', '0916000019', DATE '1997-08-20', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079811452347'),
('f1111111-0020-4000-8000-000000000020', 'runner20@raceday.vn', 'runner20', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đặng Nhật Nam', '0916000020', DATE '1998-09-21', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079984234716'),
('f1111111-0021-4000-8000-000000000021', 'runner21@raceday.vn', 'runner21', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Bùi Phương Anh', '0916000021', DATE '1999-10-22', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079336109642'),
('f1111111-0022-4000-8000-000000000022', 'runner22@raceday.vn', 'runner22', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Ngô Hải Đăng', '0916000022', DATE '2000-11-23', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079607577584'),
('f1111111-0023-4000-8000-000000000023', 'runner23@raceday.vn', 'runner23', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Đỗ Thu Trang', '0916000023', DATE '2001-12-24', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079685154150'),
('f1111111-0024-4000-8000-000000000024', 'runner24@raceday.vn', 'runner24', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Huỳnh Trọng Nghĩa', '0916000024', DATE '1990-01-25', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079065121477'),
('f1111111-0025-4000-8000-000000000025', 'runner25@raceday.vn', 'runner25', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Võ Kim Ngân', '0916000025', DATE '1991-02-01', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079249879635'),
('f1111111-0026-4000-8000-000000000026', 'runner26@raceday.vn', 'runner26', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phan Thành Đạt', '0916000026', DATE '1992-03-02', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079488743401'),
('f1111111-0027-4000-8000-000000000027', 'runner27@raceday.vn', 'runner27', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Trịnh Ngọc Ánh', '0916000027', DATE '1993-04-03', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079800807807'),
('f1111111-0028-4000-8000-000000000028', 'runner28@raceday.vn', 'runner28', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lý Công Hậu', '0916000028', DATE '1994-05-04', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079204728558'),
('f1111111-0029-4000-8000-000000000029', 'runner29@raceday.vn', 'runner29', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Dương Tường Vi', '0916000029', DATE '1995-06-05', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079355670136'),
('f1111111-0030-4000-8000-000000000030', 'runner30@raceday.vn', 'runner30', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Tạ Quang Khải', '0916000030', DATE '1996-07-06', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079831482781'),
('f1111111-0031-4000-8000-000000000031', 'runner31@raceday.vn', 'runner31', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Nguyễn Hà My', '0916000031', DATE '1997-08-07', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079754151691'),
('f1111111-0032-4000-8000-000000000032', 'runner32@raceday.vn', 'runner32', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Lương Tiến Dũng', '0916000032', DATE '1998-09-08', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079187684017'),
('f1111111-0033-4000-8000-000000000033', 'runner33@raceday.vn', 'runner33', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Mai Hồng Nhung', '0916000033', DATE '1999-10-09', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079835563047'),
('f1111111-0034-4000-8000-000000000034', 'runner34@raceday.vn', 'runner34', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Châu Vĩnh Hưng', '0916000034', DATE '2000-11-10', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079947103620'),
('f1111111-0035-4000-8000-000000000035', 'runner35@raceday.vn', 'runner35', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Phùng Bảo Ngọc', '0916000035', DATE '2001-12-11', 2, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079635284754'),
('f1111111-0036-4000-8000-000000000036', 'runner36@raceday.vn', 'runner36', '22222222-2222-2222-2222-222222222222', 'AQAAAAIAAYagAAAAEL0GU8mB2QMfid3Im8FHe01P0dcyVx1CS8x/iYFvVG+sJSNBQdSG/jVe1lH2rTZSEw==', 'Kiều Minh Hiếu', '0916000036', DATE '1990-01-12', 1, 1, true, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00', false, '079101486760')
ON CONFLICT (user_id) DO NOTHING;

INSERT INTO iam.profiles (user_id, description, contact_email, contact_phone, verification_status, verified_at, verified_by)
VALUES
('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Tài khoản demo — Nguyễn Văn Quản Trị', 'admin@raceday.vn', '0901000001', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f7777777-7777-4777-8777-777777777777', 'Tài khoản demo — Trần Quản Lý Gói', 'manager@raceday.vn', '0907000099', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('dddddddd-dddd-dddd-dddd-dddddddddddd', 'Tài khoản demo — Lê Hoàng Cường', 'cuong.le@raceday.vn', '0904000004', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('d0000002-0000-4000-8000-000000000001', 'Tài khoản demo — Saigon Endurance Sports', 'btc.saigon@raceday.vn', '0909888777', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1444444-0001-4000-8000-000000000001', 'Tài khoản demo — Nguyễn Điều Phối Một', 'coord1@raceday.vn', '0911000001', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1444444-0002-4000-8000-000000000002', 'Tài khoản demo — Trần Điều Phối Hai', 'coord2@raceday.vn', '0911000002', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1444444-0003-4000-8000-000000000003', 'Tài khoản demo — Lê Điều Phối Ba', 'coord3@raceday.vn', '0911000003', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1444444-0004-4000-8000-000000000004', 'Tài khoản demo — Phạm Điều Phối Bốn', 'coord4@raceday.vn', '0911000004', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1666666-0001-4000-8000-000000000001', 'Tài khoản demo — Ngô Tình Nguyện Một', 'vol1@raceday.vn', '0913000001', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1666666-0002-4000-8000-000000000002', 'Tài khoản demo — Đỗ Tình Nguyện Hai', 'vol2@raceday.vn', '0913000002', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1555555-0001-4000-8000-000000000001', 'Tài khoản demo — Hoàng Ảnh Một', 'photo1@raceday.vn', '0912000001', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('a1555555-0002-4000-8000-000000000002', 'Tài khoản demo — Vũ Ảnh Hai', 'photo2@raceday.vn', '0912000002', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Tài khoản demo — Nguyễn Văn An', 'an.nguyen@raceday.vn', '0902000002', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('cccccccc-cccc-cccc-cccc-cccccccccccc', 'Tài khoản demo — Trần Văn Bình', 'binh.tran@raceday.vn', '0903000003', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'Tài khoản demo — Phạm Minh Dũng', 'dung.pham@raceday.vn', '0905000005', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0001-4000-8000-000000000001', 'Tài khoản demo — Lê Thị Hoa', 'hoa.le@raceday.vn', '0906000006', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0002-4000-8000-000000000002', 'Tài khoản demo — Võ Quốc Khánh', 'khanh.vo@raceday.vn', '0907000007', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0003-4000-8000-000000000003', 'Tài khoản demo — Phạm Ngọc Lan', 'lan.pham@raceday.vn', '0908000008', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0004-4000-8000-000000000004', 'Tài khoản demo — Đỗ Hoàng Minh', 'minh.do@raceday.vn', '0909000009', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0005-4000-8000-000000000005', 'Tài khoản demo — Bùi Thanh Nga', 'nga.bui@raceday.vn', '0910000010', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0006-4000-8000-000000000006', 'Tài khoản demo — Hoàng Văn Phúc', 'phuc.hoang@raceday.vn', '0911000011', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0007-4000-8000-000000000007', 'Tài khoản demo — Đào Mỹ Quỳnh', 'quynh.dao@raceday.vn', '0912000012', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0008-4000-8000-000000000008', 'Tài khoản demo — Ngô Đức Sơn', 'son.ngo@raceday.vn', '0913000013', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0009-4000-8000-000000000009', 'Tài khoản demo — Lý Bảo Trâm', 'tram.ly@raceday.vn', '0914000014', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0010-4000-8000-000000000010', 'Tài khoản demo — Mai Khánh Uyên', 'uyen.mai@raceday.vn', '0915000015', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0014-4000-8000-000000000014', 'Tài khoản demo — Vũ Gia Bảo', 'runner14@raceday.vn', '0916000014', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0015-4000-8000-000000000015', 'Tài khoản demo — Nguyễn Thảo Vy', 'runner15@raceday.vn', '0916000015', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0016-4000-8000-000000000016', 'Tài khoản demo — Trần Quốc Trung', 'runner16@raceday.vn', '0916000016', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0017-4000-8000-000000000017', 'Tài khoản demo — Lê Minh Thư', 'runner17@raceday.vn', '0916000017', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0018-4000-8000-000000000018', 'Tài khoản demo — Phạm Tuấn Kiệt', 'runner18@raceday.vn', '0916000018', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0019-4000-8000-000000000019', 'Tài khoản demo — Hoàng Diệu Linh', 'runner19@raceday.vn', '0916000019', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0020-4000-8000-000000000020', 'Tài khoản demo — Đặng Nhật Nam', 'runner20@raceday.vn', '0916000020', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0021-4000-8000-000000000021', 'Tài khoản demo — Bùi Phương Anh', 'runner21@raceday.vn', '0916000021', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0022-4000-8000-000000000022', 'Tài khoản demo — Ngô Hải Đăng', 'runner22@raceday.vn', '0916000022', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0023-4000-8000-000000000023', 'Tài khoản demo — Đỗ Thu Trang', 'runner23@raceday.vn', '0916000023', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0024-4000-8000-000000000024', 'Tài khoản demo — Huỳnh Trọng Nghĩa', 'runner24@raceday.vn', '0916000024', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0025-4000-8000-000000000025', 'Tài khoản demo — Võ Kim Ngân', 'runner25@raceday.vn', '0916000025', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0026-4000-8000-000000000026', 'Tài khoản demo — Phan Thành Đạt', 'runner26@raceday.vn', '0916000026', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0027-4000-8000-000000000027', 'Tài khoản demo — Trịnh Ngọc Ánh', 'runner27@raceday.vn', '0916000027', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0028-4000-8000-000000000028', 'Tài khoản demo — Lý Công Hậu', 'runner28@raceday.vn', '0916000028', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0029-4000-8000-000000000029', 'Tài khoản demo — Dương Tường Vi', 'runner29@raceday.vn', '0916000029', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0030-4000-8000-000000000030', 'Tài khoản demo — Tạ Quang Khải', 'runner30@raceday.vn', '0916000030', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0031-4000-8000-000000000031', 'Tài khoản demo — Nguyễn Hà My', 'runner31@raceday.vn', '0916000031', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0032-4000-8000-000000000032', 'Tài khoản demo — Lương Tiến Dũng', 'runner32@raceday.vn', '0916000032', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0033-4000-8000-000000000033', 'Tài khoản demo — Mai Hồng Nhung', 'runner33@raceday.vn', '0916000033', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0034-4000-8000-000000000034', 'Tài khoản demo — Châu Vĩnh Hưng', 'runner34@raceday.vn', '0916000034', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0035-4000-8000-000000000035', 'Tài khoản demo — Phùng Bảo Ngọc', 'runner35@raceday.vn', '0916000035', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed'),
('f1111111-0036-4000-8000-000000000036', 'Tài khoản demo — Kiều Minh Hiếu', 'runner36@raceday.vn', '0916000036', 2, TIMESTAMPTZ '2026-01-01 00:00:00+00', 'capstone-seed')
ON CONFLICT (user_id) DO NOTHING;

-- 3. Platform Finance Settings & Organizer Bank Accounts
INSERT INTO finance.platform_settings (
  "Id", "PlatformFeePercent", "PreEventWithdrawPercent", "PostEventWithdrawPercent",
  "MinPayoutAmount", "FullRefundPercent", "PartialRefundPercent", "AllowRefundAfterEventStart",
  "Notes", "UpdatedAtUtc"
) VALUES (
  'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee', 10.00, 30.00, 70.00,
  1000.00, 100.00, 85.00, false,
  'Phí 10%. Giải ngân: tạm ứng 30% từ T-4 tuần; 70% còn lại sau giải. Yêu cầu hoàn VĐV: lỗi hệ thống duyệt hoàn 100%.',
  TIMESTAMPTZ '2026-12-09 00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO finance.organizer_bank_accounts (
  "Id", "OrganizerUserId", "BankName", "AccountNumber", "AccountHolderName", "Branch", "TransferNote", "Bin", "UpdatedAtUtc", "VerifiedAtUtc"
) VALUES
(
  '29593156-aff3-4323-b7fc-ec08b626aeb1', 'dddddddd-dddd-dddd-dddd-dddddddddddd',
  'MBBank', '0941239461', 'TRAN HUY HOANG', 'Chi nhánh TP.HCM', 'Giai ngan RaceDay BTC', '970422',
  TIMESTAMPTZ '2026-12-08 19:16:18+00', TIMESTAMPTZ '2026-12-08 19:14:44+00'
),
(
  'd0000002-0001-4000-8000-000000000001', 'd0000002-0000-4000-8000-000000000001',
  'Vietcombank', '0123456789', 'SAIGON ENDURANCE SPORTS', 'TP.HCM', 'Giai ngan Saigon Endurance', '970436',
  TIMESTAMPTZ '2026-12-08 19:16:18+00', TIMESTAMPTZ '2026-12-08 19:14:44+00'
) ON CONFLICT ("OrganizerUserId") DO NOTHING;

-- 4. Package Purchases & Package Payments
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  'a33d6e34-1ecc-5b55-948c-e44306be4636', NULL, 'dddddddd-dddd-dddd-dddd-dddddddddddd', 195000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-d1000001', 880100000000000, NULL, TIMESTAMPTZ '2026-10-15T03:00:00+00',
  TIMESTAMPTZ '2026-10-15T03:00:00+00', TIMESTAMPTZ '2026-10-15T03:00:00+00', 'EventPackage', 'a15b90ce-7955-5de2-8747-fcd3363cb063',
  19305000.00, 19500000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'a15b90ce-7955-5de2-8747-fcd3363cb063', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Ban tổ chức RaceDay Sài Gòn', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'TP. Thủ Đức, TP. Hồ Chí Minh', NULL,
  12, 2000, 'RACEDAY50', 7500000.00, 12000000.00, 19305000.00, 195000.00,
  'VND', 'Paid', 'a33d6e34-1ecc-5b55-948c-e44306be4636', 'd1000001-0000-4000-8000-000000000001', TIMESTAMPTZ '2027-10-15T03:00:00+00', TIMESTAMPTZ '2026-10-15T03:00:00+00', TIMESTAMPTZ '2026-10-15T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  'e1ab5fbd-2f2f-5691-afb6-7a8bb4f25f47', NULL, 'dddddddd-dddd-dddd-dddd-dddddddddddd', 195000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-d2000002', 880200000000000, NULL, TIMESTAMPTZ '2026-09-01T03:00:00+00',
  TIMESTAMPTZ '2026-09-01T03:00:00+00', TIMESTAMPTZ '2026-09-01T03:00:00+00', 'EventPackage', '69c127fd-39cb-5f17-b807-b7bb57105735',
  19305000.00, 19500000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '69c127fd-39cb-5f17-b807-b7bb57105735', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Ban tổ chức RaceDay Đà Lạt', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'Đà Lạt, Lâm Đồng', NULL,
  12, 2000, 'RACEDAY50', 7500000.00, 12000000.00, 19305000.00, 195000.00,
  'VND', 'Paid', 'e1ab5fbd-2f2f-5691-afb6-7a8bb4f25f47', 'd2000002-0000-4000-8000-000000000002', TIMESTAMPTZ '2027-09-01T03:00:00+00', TIMESTAMPTZ '2026-09-01T03:00:00+00', TIMESTAMPTZ '2026-09-01T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  '81976dbd-e314-5634-aa16-8b528f03deab', NULL, 'd0000002-0000-4000-8000-000000000001', 7250000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-d3000003', 880300000000000, NULL, TIMESTAMPTZ '2026-11-15T03:00:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 'EventPackage', 'df6df02c-1d84-517e-97b4-c3a70ceba12f',
  7250000.00, 14500000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'df6df02c-1d84-517e-97b4-c3a70ceba12f', 'd0000002-0000-4000-8000-000000000001', 'Saigon Endurance Sports', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'Quận 1, TP. Hồ Chí Minh', NULL,
  12, 1000, 'RACEDAY50', 7500000.00, 7000000.00, 7250000.00, 7250000.00,
  'VND', 'Paid', '81976dbd-e314-5634-aa16-8b528f03deab', 'd3000003-0000-4000-8000-000000000003', TIMESTAMPTZ '2027-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  '203f26ac-d878-5b3f-924a-f4d226ec6bc8', NULL, 'd0000002-0000-4000-8000-000000000001', 7250000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-d4000004', 880400000000000, NULL, TIMESTAMPTZ '2026-11-20T03:00:00+00',
  TIMESTAMPTZ '2026-11-20T03:00:00+00', TIMESTAMPTZ '2026-11-20T03:00:00+00', 'EventPackage', 'a5b2535c-2b39-5409-bece-2d07052450fd',
  7250000.00, 14500000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'a5b2535c-2b39-5409-bece-2d07052450fd', 'd0000002-0000-4000-8000-000000000001', 'Saigon Endurance Sports', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'Quận Tây Hồ, Hà Nội', NULL,
  12, 1000, 'RACEDAY50', 7500000.00, 7000000.00, 7250000.00, 7250000.00,
  'VND', 'Paid', '203f26ac-d878-5b3f-924a-f4d226ec6bc8', 'd4000004-0000-4000-8000-000000000004', TIMESTAMPTZ '2027-11-20T03:00:00+00', TIMESTAMPTZ '2026-11-20T03:00:00+00', TIMESTAMPTZ '2026-11-20T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  'b9a6feb4-724f-5f1e-9f36-baf13527ced8', NULL, 'dddddddd-dddd-dddd-dddd-dddddddddddd', 8750000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-d5000005', 880500000000000, NULL, TIMESTAMPTZ '2026-11-25T03:00:00+00',
  TIMESTAMPTZ '2026-11-25T03:00:00+00', TIMESTAMPTZ '2026-11-25T03:00:00+00', 'EventPackage', '79c20180-cb6a-5ff8-90c6-103348fcacc0',
  8750000.00, 17500000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '79c20180-cb6a-5ff8-90c6-103348fcacc0', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Ban tổ chức RaceDay Miền Trung', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'Sơn Trà, Đà Nẵng', NULL,
  12, 1500, 'RACEDAY50', 7500000.00, 10000000.00, 8750000.00, 8750000.00,
  'VND', 'Paid', 'b9a6feb4-724f-5f1e-9f36-baf13527ced8', 'd5000005-0000-4000-8000-000000000005', TIMESTAMPTZ '2027-11-25T03:00:00+00', TIMESTAMPTZ '2026-11-25T03:00:00+00', TIMESTAMPTZ '2026-11-25T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount","PromoCode"
) VALUES (
  'f3fa2667-b2ff-562e-8e9e-a8a3417f41f3', NULL, 'dddddddd-dddd-dddd-dddd-dddddddddddd', 5500000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pkg-c0ffeeee', 880700000000000, NULL, TIMESTAMPTZ '2026-10-20T03:00:00+00',
  TIMESTAMPTZ '2026-10-20T03:00:00+00', TIMESTAMPTZ '2026-10-20T03:00:00+00', 'EventPackage', 'f2631721-7ba0-5486-abff-f700376a51a9',
  5500000.00, 11000000.00, 'RACEDAY50'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.package_purchases (
  "Id","OrganizerUserId","OrgName","OrgIntro","OrgAddress","InvoiceInfo",
  "DurationMonths","ParticipantCap","PromoCode","BasePrice","CapacityFee","Discount","TotalAmount",
  "Currency","Status","PaymentId","CreatedEventId","PackageExpiresAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'f2631721-7ba0-5486-abff-f700376a51a9', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Bộ thể thao và du lịch quốc gia', 'Đơn vị tổ chức giải chạy chuyên nghiệp RaceDay', 'Đà Lạt, Lâm Đồng', NULL,
  12, 500, 'RACEDAY50', 7500000.00, 3500000.00, 5500000.00, 5500000.00,
  'VND', 'Paid', 'f3fa2667-b2ff-562e-8e9e-a8a3417f41f3', 'c0ffeeee-0001-4000-8000-000000000001', TIMESTAMPTZ '2027-12-30T03:00:00+00', TIMESTAMPTZ '2026-10-20T03:00:00+00', TIMESTAMPTZ '2026-10-20T03:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;

-- 5. Race Events (Ev1 Today Ops + Ev2 Completed Full Flow + Ev3/4/5 Open + Ev7 PendingApproval)
INSERT INTO event.race_events (
  "Id","OrganizerUserId","Name","Tagline","BannerImage","Location",
  coord_lat, coord_lng, "EventDate","StartTime","EndDate","Status",
  org_name, org_legal_entity, org_email, org_phone, org_website, org_verified,
  org_account_holder, org_account_number, org_bank_name, org_bank_branch, org_transfer_note,
  "TotalRunnersCap", weather_temp, weather_condition, weather_humidity,
  "TicketPricingJson","MerchandiseJson","RulesJson","Description",
  "CreatedAtUtc","UpdatedAtUtc","SubmittedAtUtc","ReviewedAtUtc",
  "PackageExpiresAtUtc","PackagePurchaseId","RegistrationOpensAtUtc","RegistrationClosesAtUtc",
  "KitPickupOpensAt","KitPickupClosesAt","KitPickupLocation"
) VALUES (
  'd1000001-0000-4000-8000-000000000001', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Sài Gòn Riverside Marathon 2026', 'Giải chạy ngày đua hôm nay — đầy đủ vận hành trực tiếp', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261026083928-28c0439995fe4fbd846bd70d05409902.jpg', 'Khu đô thị Thủ Thiêm, TP. Thủ Đức, TP. Hồ Chí Minh',
  10.865929, 106.800305, DATE '2026-12-09', TIME '05:00:00', DATE '2026-12-09', 'Closed',
  'Ban tổ chức RaceDay Sài Gòn', 'Công ty Cổ phần Sự kiện RaceDay Việt Nam', 'cuong.le@raceday.vn', '0904000004', 'https://raceday.site', true,
  'TRAN HUY HOANG', '0941239461', 'MBBank', 'TP.HCM', 'Giai ngan RaceDay',
  1200, '26°C', 'Quang mây', '72%',
  $j${"byDistanceName":{"5KM Sunset Run":{"basePrice":900000,"phases":[]},"10KM Competitive":{"basePrice":1200000,"phases":[]},"21KM Half Marathon":{"basePrice":1600000,"phases":[]}}}$j$::jsonb, '{}'::jsonb, $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb, 'Giải chạy ven sông Sài Gòn diễn ra trong ngày hôm nay (09/12/2026). Đã đóng cổng đăng ký để bước vào vận hành Race Day: check-in QR, nhận Race Kit, bản đồ GPS nhân sự, xử lý SOS và mô phỏng đường chạy.',
  TIMESTAMPTZ '2026-10-15T04:00:00+00', NOW(), TIMESTAMPTZ '2026-10-15T04:30:00+00', TIMESTAMPTZ '2026-10-15T05:00:00+00',
  TIMESTAMPTZ '2027-10-15T03:00:00+00', 'a15b90ce-7955-5de2-8747-fcd3363cb063', TIMESTAMPTZ '2026-10-15T05:00:00+00', TIMESTAMPTZ '2026-12-08T16:59:59+00',
  TIMESTAMP '2026-12-07 08:00:00', TIMESTAMP '2026-12-09 22:00:00', 'Quảng trường Thủ Thiêm, TP. Thủ Đức, TP. Hồ Chí Minh'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "BannerImage" = EXCLUDED."BannerImage",
  "Location" = EXCLUDED."Location",
  "EventDate" = EXCLUDED."EventDate",
  "StartTime" = EXCLUDED."StartTime",
  "EndDate" = EXCLUDED."EndDate",
  "Status" = EXCLUDED."Status",
  "TicketPricingJson" = EXCLUDED."TicketPricingJson",
  "RulesJson" = EXCLUDED."RulesJson",
  "RegistrationOpensAtUtc" = EXCLUDED."RegistrationOpensAtUtc",
  "RegistrationClosesAtUtc" = EXCLUDED."RegistrationClosesAtUtc",
  "KitPickupOpensAt" = EXCLUDED."KitPickupOpensAt",
  "KitPickupClosesAt" = EXCLUDED."KitPickupClosesAt",
  "KitPickupLocation" = EXCLUDED."KitPickupLocation",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.race_events (
  "Id","OrganizerUserId","Name","Tagline","BannerImage","Location",
  coord_lat, coord_lng, "EventDate","StartTime","EndDate","Status",
  org_name, org_legal_entity, org_email, org_phone, org_website, org_verified,
  org_account_holder, org_account_number, org_bank_name, org_bank_branch, org_transfer_note,
  "TotalRunnersCap", weather_temp, weather_condition, weather_humidity,
  "TicketPricingJson","MerchandiseJson","RulesJson","Description",
  "CreatedAtUtc","UpdatedAtUtc","SubmittedAtUtc","ReviewedAtUtc",
  "PackageExpiresAtUtc","PackagePurchaseId","RegistrationOpensAtUtc","RegistrationClosesAtUtc",
  "KitPickupOpensAt","KitPickupClosesAt","KitPickupLocation"
) VALUES (
  'd2000002-0000-4000-8000-000000000002', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Đà Lạt Heritage Marathon 2026', 'Giải chạy đã hoàn thành — đầy đủ kết quả, chứng nhận, trao giải, ảnh BIB & đối soát', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261014050309-e4acb88688834678bb3bcf52b5971454.JPG', 'TTC World - Thung Lũng Tình Yêu, Đà Lạt, Lâm Đồng',
  11.9702, 108.4487, DATE '2026-11-29', TIME '05:00:00', DATE '2026-11-29', 'Completed',
  'Ban tổ chức RaceDay Đà Lạt', 'Công ty Cổ phần Sự kiện RaceDay Việt Nam', 'cuong.le@raceday.vn', '0904000004', 'https://raceday.site', true,
  'TRAN HUY HOANG', '0941239461', 'MBBank', 'TP.HCM', 'Giai ngan RaceDay',
  1500, '26°C', 'Quang mây', '72%',
  $j${"byDistanceName":{"5KM Heritage Run":{"basePrice":600000,"phases":[]},"10KM Pine Trail":{"basePrice":1100000,"phases":[]},"21KM Half Marathon":{"basePrice":1600000,"phases":[]},"42KM Full Marathon":{"basePrice":2200000,"phases":[]}}}$j$::jsonb, '{}'::jsonb, $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb, 'Giải chạy cung đường cao nguyên Đà Lạt đã hoàn thành trọn vẹn với 4 cự ly 5KM, 10KM, 21KM và 42KM. Đã công bố bảng xếp hạng, cấp chứng nhận điện tử, trao thưởng, mở kho ảnh tìm theo BIB và đối soát tài chính PayOS.',
  TIMESTAMPTZ '2026-10-15T04:00:00+00', NOW(), TIMESTAMPTZ '2026-10-15T04:30:00+00', TIMESTAMPTZ '2026-10-15T05:00:00+00',
  TIMESTAMPTZ '2027-09-01T03:00:00+00', '69c127fd-39cb-5f17-b807-b7bb57105735', TIMESTAMPTZ '2026-09-05T05:00:00+00', TIMESTAMPTZ '2026-11-25T16:59:59+00',
  TIMESTAMP '2026-11-27 08:00:00', TIMESTAMP '2026-11-28 20:00:00', 'Quảng trường Lâm Viên, Đà Lạt, Lâm Đồng'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "BannerImage" = EXCLUDED."BannerImage",
  "Location" = EXCLUDED."Location",
  "EventDate" = EXCLUDED."EventDate",
  "StartTime" = EXCLUDED."StartTime",
  "EndDate" = EXCLUDED."EndDate",
  "Status" = EXCLUDED."Status",
  "TicketPricingJson" = EXCLUDED."TicketPricingJson",
  "RulesJson" = EXCLUDED."RulesJson",
  "RegistrationOpensAtUtc" = EXCLUDED."RegistrationOpensAtUtc",
  "RegistrationClosesAtUtc" = EXCLUDED."RegistrationClosesAtUtc",
  "KitPickupOpensAt" = EXCLUDED."KitPickupOpensAt",
  "KitPickupClosesAt" = EXCLUDED."KitPickupClosesAt",
  "KitPickupLocation" = EXCLUDED."KitPickupLocation",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.race_events (
  "Id","OrganizerUserId","Name","Tagline","BannerImage","Location",
  coord_lat, coord_lng, "EventDate","StartTime","EndDate","Status",
  org_name, org_legal_entity, org_email, org_phone, org_website, org_verified,
  org_account_holder, org_account_number, org_bank_name, org_bank_branch, org_transfer_note,
  "TotalRunnersCap", weather_temp, weather_condition, weather_humidity,
  "TicketPricingJson","MerchandiseJson","RulesJson","Description",
  "CreatedAtUtc","UpdatedAtUtc","SubmittedAtUtc","ReviewedAtUtc",
  "PackageExpiresAtUtc","PackagePurchaseId","RegistrationOpensAtUtc","RegistrationClosesAtUtc",
  "KitPickupOpensAt","KitPickupClosesAt","KitPickupLocation"
) VALUES (
  'd3000003-0000-4000-8000-000000000003', 'd0000002-0000-4000-8000-000000000001', 'Saigon Night Run 2027', 'Chạy đêm rực rỡ ánh đèn giữa lòng Sài Gòn', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261026083928-28c0439995fe4fbd846bd70d05409902.jpg', 'Phố đi bộ Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh',
  10.7745, 106.7035, DATE '2027-02-14', TIME '19:30:00', DATE '2027-02-14', 'RegistrationOpen',
  'Saigon Endurance Sports', 'Công ty Cổ phần Sự kiện RaceDay Việt Nam', 'btc.saigon@raceday.vn', '0909888777', 'https://raceday.site', true,
  'TRAN HUY HOANG', '0941239461', 'MBBank', 'TP.HCM', 'Giai ngan RaceDay',
  1000, '26°C', 'Quang mây', '72%',
  $j${"byDistanceName":{"5KM Night Spark":{"basePrice":390000,"phases":[]},"10KM Saigon River":{"basePrice":590000,"phases":[]}}}$j$::jsonb, '{}'::jsonb, $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb, 'Trải nghiệm cung đường chạy đêm sôi động qua các tuyến phố trung tâm TP. Hồ Chí Minh, phù hợp cho cả runner mới bắt đầu và người chạy tốc độ.',
  TIMESTAMPTZ '2026-10-15T04:00:00+00', NOW(), TIMESTAMPTZ '2026-10-15T04:30:00+00', TIMESTAMPTZ '2026-10-15T05:00:00+00',
  TIMESTAMPTZ '2027-11-15T03:00:00+00', 'df6df02c-1d84-517e-97b4-c3a70ceba12f', TIMESTAMPTZ '2026-11-15T05:00:00+00', TIMESTAMPTZ '2027-02-10T16:59:59+00',
  TIMESTAMP '2027-02-12 09:00:00', TIMESTAMP '2027-02-14 17:00:00', 'Nhà hát Thành Phố, Quận 1, TP. Hồ Chí Minh'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "BannerImage" = EXCLUDED."BannerImage",
  "Location" = EXCLUDED."Location",
  "EventDate" = EXCLUDED."EventDate",
  "StartTime" = EXCLUDED."StartTime",
  "EndDate" = EXCLUDED."EndDate",
  "Status" = EXCLUDED."Status",
  "TicketPricingJson" = EXCLUDED."TicketPricingJson",
  "RulesJson" = EXCLUDED."RulesJson",
  "RegistrationOpensAtUtc" = EXCLUDED."RegistrationOpensAtUtc",
  "RegistrationClosesAtUtc" = EXCLUDED."RegistrationClosesAtUtc",
  "KitPickupOpensAt" = EXCLUDED."KitPickupOpensAt",
  "KitPickupClosesAt" = EXCLUDED."KitPickupClosesAt",
  "KitPickupLocation" = EXCLUDED."KitPickupLocation",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.race_events (
  "Id","OrganizerUserId","Name","Tagline","BannerImage","Location",
  coord_lat, coord_lng, "EventDate","StartTime","EndDate","Status",
  org_name, org_legal_entity, org_email, org_phone, org_website, org_verified,
  org_account_holder, org_account_number, org_bank_name, org_bank_branch, org_transfer_note,
  "TotalRunnersCap", weather_temp, weather_condition, weather_humidity,
  "TicketPricingJson","MerchandiseJson","RulesJson","Description",
  "CreatedAtUtc","UpdatedAtUtc","SubmittedAtUtc","ReviewedAtUtc",
  "PackageExpiresAtUtc","PackagePurchaseId","RegistrationOpensAtUtc","RegistrationClosesAtUtc",
  "KitPickupOpensAt","KitPickupClosesAt","KitPickupLocation"
) VALUES (
  'd4000004-0000-4000-8000-000000000004', 'd0000002-0000-4000-8000-000000000001', 'Hanoi West Lake Half Marathon 2027', 'Một vòng Hồ Tây đón bình minh Thủ đô', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261014050309-e4acb88688834678bb3bcf52b5971454.JPG', 'Phủ Tây Hồ, Quận Tây Hồ, Hà Nội',
  21.0585, 105.8172, DATE '2027-03-21', TIME '05:15:00', DATE '2027-03-21', 'RegistrationOpen',
  'Saigon Endurance Sports', 'Công ty Cổ phần Sự kiện RaceDay Việt Nam', 'btc.saigon@raceday.vn', '0909888777', 'https://raceday.site', true,
  'TRAN HUY HOANG', '0941239461', 'MBBank', 'TP.HCM', 'Giai ngan RaceDay',
  1000, '26°C', 'Quang mây', '72%',
  $j${"byDistanceName":{"10KM West Lake":{"basePrice":650000,"phases":[]},"21KM Half Marathon":{"basePrice":1150000,"phases":[]}}}$j$::jsonb, '{}'::jsonb, $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb, 'Cung đường ven Hồ Tây phẳng và thoáng mát vào tiết xuân Hà Nội, lý tưởng để chinh phục thành tích cá nhân (PB) cự ly 10KM và 21KM.',
  TIMESTAMPTZ '2026-10-15T04:00:00+00', NOW(), TIMESTAMPTZ '2026-10-15T04:30:00+00', TIMESTAMPTZ '2026-10-15T05:00:00+00',
  TIMESTAMPTZ '2027-11-20T03:00:00+00', 'a5b2535c-2b39-5409-bece-2d07052450fd', TIMESTAMPTZ '2026-11-20T05:00:00+00', TIMESTAMPTZ '2027-03-18T16:59:59+00',
  TIMESTAMP '2027-03-19 08:30:00', TIMESTAMP '2027-03-20 20:00:00', 'Công viên nước Hồ Tây, Tây Hồ, Hà Nội'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "BannerImage" = EXCLUDED."BannerImage",
  "Location" = EXCLUDED."Location",
  "EventDate" = EXCLUDED."EventDate",
  "StartTime" = EXCLUDED."StartTime",
  "EndDate" = EXCLUDED."EndDate",
  "Status" = EXCLUDED."Status",
  "TicketPricingJson" = EXCLUDED."TicketPricingJson",
  "RulesJson" = EXCLUDED."RulesJson",
  "RegistrationOpensAtUtc" = EXCLUDED."RegistrationOpensAtUtc",
  "RegistrationClosesAtUtc" = EXCLUDED."RegistrationClosesAtUtc",
  "KitPickupOpensAt" = EXCLUDED."KitPickupOpensAt",
  "KitPickupClosesAt" = EXCLUDED."KitPickupClosesAt",
  "KitPickupLocation" = EXCLUDED."KitPickupLocation",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.race_events (
  "Id","OrganizerUserId","Name","Tagline","BannerImage","Location",
  coord_lat, coord_lng, "EventDate","StartTime","EndDate","Status",
  org_name, org_legal_entity, org_email, org_phone, org_website, org_verified,
  org_account_holder, org_account_number, org_bank_name, org_bank_branch, org_transfer_note,
  "TotalRunnersCap", weather_temp, weather_condition, weather_humidity,
  "TicketPricingJson","MerchandiseJson","RulesJson","Description",
  "CreatedAtUtc","UpdatedAtUtc","SubmittedAtUtc","ReviewedAtUtc",
  "PackageExpiresAtUtc","PackagePurchaseId","RegistrationOpensAtUtc","RegistrationClosesAtUtc",
  "KitPickupOpensAt","KitPickupClosesAt","KitPickupLocation"
) VALUES (
  'd5000005-0000-4000-8000-000000000005', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Da Nang Coastal Marathon 2027', 'Chinh phục cung đường biển Mỹ Khê - Bán đảo Sơn Trà', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261026083928-28c0439995fe4fbd846bd70d05409902.jpg', 'Công viên Biển Đông, Sơn Trà, Đà Nẵng',
  16.07, 108.2463, DATE '2027-04-18', TIME '04:30:00', DATE '2027-04-18', 'RegistrationOpen',
  'Ban tổ chức RaceDay Miền Trung', 'Công ty Cổ phần Sự kiện RaceDay Việt Nam', 'cuong.le@raceday.vn', '0904000004', 'https://raceday.site', true,
  'TRAN HUY HOANG', '0941239461', 'MBBank', 'TP.HCM', 'Giai ngan RaceDay',
  1500, '26°C', 'Quang mây', '72%',
  $j${"byDistanceName":{"21KM Han River":{"basePrice":1100000,"phases":[]},"42KM Son Tra Marathon":{"basePrice":1850000,"phases":[]}}}$j$::jsonb, '{}'::jsonb, $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb, 'Giải chạy ven biển tiêu chuẩn quốc tế tại Đà Nẵng đi qua cầu Rồng, đường Võ Nguyên Giáp và chân núi Sơn Trà với cự ly 21KM và 42KM.',
  TIMESTAMPTZ '2026-10-15T04:00:00+00', NOW(), TIMESTAMPTZ '2026-10-15T04:30:00+00', TIMESTAMPTZ '2026-10-15T05:00:00+00',
  TIMESTAMPTZ '2027-11-25T03:00:00+00', '79c20180-cb6a-5ff8-90c6-103348fcacc0', TIMESTAMPTZ '2026-11-25T05:00:00+00', TIMESTAMPTZ '2027-04-14T16:59:59+00',
  TIMESTAMP '2027-04-16 08:00:00', TIMESTAMP '2027-04-17 20:00:00', 'Công viên Biển Đông, Đà Nẵng'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "Tagline" = EXCLUDED."Tagline",
  "BannerImage" = EXCLUDED."BannerImage",
  "Location" = EXCLUDED."Location",
  "EventDate" = EXCLUDED."EventDate",
  "StartTime" = EXCLUDED."StartTime",
  "EndDate" = EXCLUDED."EndDate",
  "Status" = EXCLUDED."Status",
  "TicketPricingJson" = EXCLUDED."TicketPricingJson",
  "RulesJson" = EXCLUDED."RulesJson",
  "RegistrationOpensAtUtc" = EXCLUDED."RegistrationOpensAtUtc",
  "RegistrationClosesAtUtc" = EXCLUDED."RegistrationClosesAtUtc",
  "KitPickupOpensAt" = EXCLUDED."KitPickupOpensAt",
  "KitPickupClosesAt" = EXCLUDED."KitPickupClosesAt",
  "KitPickupLocation" = EXCLUDED."KitPickupLocation",
  "UpdatedAtUtc" = NOW();

-- Cap nhat Giai 7 (PendingApproval) du ho so + goi + cua so dang ky de Manager duyet duoc ngay
UPDATE event.race_events SET
  "Location" = 'Vườn Quốc Gia Bidoup - Núi Bà, Đà Lạt, Lâm Đồng',
  "TicketPricingJson" = $j${"byDistanceName":{"5KM Draft":{"basePrice":350000,"phases":[]}}}$j$::jsonb,
  "RulesJson" = $j${"items":["Tất cả vận động viên phải đeo BIB hợp lệ và gắn chip timing ở mặt trước trong suốt quá trình thi đấu.","Vận động viên xuất phát đúng giờ và chạy đúng cự ly đã đăng ký.","Không rút ngắn cung đường, không bỏ qua checkpoint hợp lệ.","Kết quả chính thức ghi nhận theo hệ thống chip RFID kết hợp xác minh thủ công."],"schedule":[{"time":"04:30","activity":"Mở cổng check-in, gửi đồ và khởi động."},{"time":"05:00","activity":"Xuất phát cự ly dài (21KM / 42KM)."},{"time":"06:00","activity":"Xuất phát cự ly 10KM."},{"time":"09:30","activity":"Trao giải và bế mạc buổi sáng."}],"penalties":["Chạy hộ / dùng BIB người khác: Truất quyền thi đấu (DQ).","Bỏ checkpoint hoặc đi ngược chiều: Không công nhận thành tích."],"guidelines":["Có mặt tại khu vực xuất phát tối thiểu 30 phút trước giờ súng nổ.","Mang theo CCCD/QR vé khi nhận Race Kit.","Bổ sung nước và điện giải đầy đủ tại các trạm tiếp tế."]}$j$::jsonb,
  "PackagePurchaseId" = 'f2631721-7ba0-5486-abff-f700376a51a9',
  "PackageExpiresAtUtc" = TIMESTAMPTZ '2027-12-30T03:00:00+00',
  "RegistrationOpensAtUtc" = TIMESTAMPTZ '2026-12-10T00:00:00+00',
  "RegistrationClosesAtUtc" = TIMESTAMPTZ '2027-11-25T16:59:59+00',
  "UpdatedAtUtc" = NOW()
WHERE "Id" = 'c0ffeeee-0001-4000-8000-000000000001';

-- 6. Distances, Map Courses, Checkpoints, Documents, Supplies
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd1000001-0001-4000-8000-000000000005', 'd1000001-0000-4000-8000-000000000001', '5KM', '5KM Sunset Run', 5.046, 400, 0, 900000.00, 'VND', '#10B981',
  '{}'::jsonb, TIME '17:30:00', TIME '21:00:00', '5', 1, 400, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'b1ee4024-ba12-538e-8e4f-5e294de60006', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', '5KM Sunset Run', 5.046, $j${"title":"5KM Sunset Run","distanceId":"d1000001-0001-4000-8000-000000000005","distanceKm":5.046,"polyline":[{"lat":10.865929,"lng":106.800305},{"lat":10.865804,"lng":106.800095},{"lat":10.865494,"lng":106.800312},{"lat":10.86498,"lng":106.799436},{"lat":10.864497,"lng":106.798626},{"lat":10.86445,"lng":106.798545},{"lat":10.86309,"lng":106.796211},{"lat":10.862776,"lng":106.795696},{"lat":10.862728,"lng":106.795619},{"lat":10.862636,"lng":106.795468},{"lat":10.862562,"lng":106.795345},{"lat":10.86251,"lng":106.795259},{"lat":10.862313,"lng":106.794921},{"lat":10.862293,"lng":106.794871},{"lat":10.86223,"lng":106.794715},{"lat":10.862135,"lng":106.794549},{"lat":10.862112,"lng":106.794509},{"lat":10.861749,"lng":106.793967},{"lat":10.861396,"lng":106.793385},{"lat":10.861159,"lng":106.792993},{"lat":10.860912,"lng":106.792568},{"lat":10.860804,"lng":106.792385},{"lat":10.860708,"lng":106.792222},{"lat":10.860405,"lng":106.791708},{"lat":10.859836,"lng":106.790743},{"lat":10.859536,"lng":106.790241},{"lat":10.858248,"lng":106.788039},{"lat":10.858146,"lng":106.787872},{"lat":10.858066,"lng":106.787742},{"lat":10.8579,"lng":106.787464},{"lat":10.857526,"lng":106.786874},{"lat":10.857126,"lng":106.786187},{"lat":10.856816,"lng":106.785661},{"lat":10.856575,"lng":106.785255},{"lat":10.854038,"lng":106.780969},{"lat":10.853832,"lng":106.780615},{"lat":10.85372,"lng":106.780423},{"lat":10.852421,"lng":106.778284},{"lat":10.852355,"lng":106.77815},{"lat":10.851583,"lng":106.776862},{"lat":10.851407,"lng":106.776593},{"lat":10.85101,"lng":106.77599},{"lat":10.850601,"lng":106.775642},{"lat":10.85044,"lng":106.775431},{"lat":10.84989,"lng":106.774787},{"lat":10.849575,"lng":106.774413},{"lat":10.849187,"lng":106.774038},{"lat":10.848548,"lng":106.773482},{"lat":10.848253,"lng":106.773265},{"lat":10.847879,"lng":106.773017},{"lat":10.84614,"lng":106.772026},{"lat":10.845759,"lng":106.771807},{"lat":10.84539,"lng":106.77147},{"lat":10.844393,"lng":106.770878},{"lat":10.844051,"lng":106.770686},{"lat":10.843996,"lng":106.770566},{"lat":10.842626,"lng":106.769778},{"lat":10.841287,"lng":106.769007},{"lat":10.840698,"lng":106.768701},{"lat":10.839291,"lng":106.767897},{"lat":10.83911,"lng":106.767784},{"lat":10.838936,"lng":106.767681},{"lat":10.837118,"lng":106.76662},{"lat":10.837034,"lng":106.766573}],"waypoints":[{"lat":10.865929,"lng":106.800305},{"lat":10.837034,"lng":106.766573}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":10.865929,"lng":106.800305,"type":"start","cutoff":"17:30"},{"id":"cp-1.682","name":"Trạm tiếp nước 1.682km","km":1.682,"lat":10.860804,"lng":106.792385,"type":"water"},{"id":"cp-3.364","name":"Checkpoint 3.364km","km":3.364,"lat":10.850601,"lng":106.775642,"type":"cp"},{"id":"cp-5.046","name":"Vạch đích 5.046km","km":5.046,"lat":10.837034,"lng":106.766573,"type":"finish","cutoff":"21:00"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '692095fe-a4a9-5eac-ab52-1830e18515a2', 'd1000001-0001-4000-8000-000000000005', 'cp-0', 'Xuất phát', 0, 10.865929, 106.800305, 'Start', '17:30', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'c3a16b53-cdc7-5e6d-bae5-f9451132dbd0', 'd1000001-0001-4000-8000-000000000005', 'cp-1.682', 'Trạm tiếp nước 1.682km', 1.682, 10.860804, 106.792385, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'c7e3253c-8d11-5386-b4ed-70d423d2d35e', 'd1000001-0001-4000-8000-000000000005', 'cp-3.364', 'Checkpoint 3.364km', 3.364, 10.850601, 106.775642, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'ffa5f7d0-5842-5ddc-a908-22e0823ca510', 'd1000001-0001-4000-8000-000000000005', 'cp-5.046', 'Vạch đích 5.046km', 5.046, 10.837034, 106.766573, 'Finish', '21:00', NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd1000001-0001-4000-8000-000000000010', 'd1000001-0000-4000-8000-000000000001', '10KM', '10KM Competitive', 10.0, 500, 0, 1200000.00, 'VND', '#F97316',
  '{}'::jsonb, TIME '06:00:00', TIME '12:30:00', '10', 401, 900, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '18955efb-8ba4-59f3-adda-01671b676240', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '10KM Competitive', 10.0, $j${"title":"10KM Competitive","distanceId":"d1000001-0001-4000-8000-000000000010","distanceKm":10.0,"polyline":[{"lat":10.83083,"lng":106.724855},{"lat":10.831141,"lng":106.725239},{"lat":10.831693,"lng":106.725917},{"lat":10.831924,"lng":106.726208},{"lat":10.832261,"lng":106.726592},{"lat":10.832714,"lng":106.727158},{"lat":10.832878,"lng":106.727334},{"lat":10.833178,"lng":106.727673},{"lat":10.833293,"lng":106.727803},{"lat":10.833913,"lng":106.728571},{"lat":10.834461,"lng":106.729251},{"lat":10.835089,"lng":106.730045},{"lat":10.835231,"lng":106.730206},{"lat":10.835894,"lng":106.731004},{"lat":10.836678,"lng":106.732},{"lat":10.836801,"lng":106.732157},{"lat":10.837087,"lng":106.73257},{"lat":10.837138,"lng":106.732636},{"lat":10.8372,"lng":106.732731},{"lat":10.837192,"lng":106.732755},{"lat":10.837186,"lng":106.732781},{"lat":10.837185,"lng":106.732801},{"lat":10.837186,"lng":106.732816},{"lat":10.837188,"lng":106.732831},{"lat":10.837192,"lng":106.732846},{"lat":10.837198,"lng":106.73286},{"lat":10.837205,"lng":106.732874},{"lat":10.837213,"lng":106.732887},{"lat":10.837223,"lng":106.732899},{"lat":10.837234,"lng":106.732909},{"lat":10.837245,"lng":106.732919},{"lat":10.837258,"lng":106.732927},{"lat":10.837272,"lng":106.732934},{"lat":10.837342,"lng":106.733051},{"lat":10.837425,"lng":106.733094},{"lat":10.837665,"lng":106.733508},{"lat":10.837916,"lng":106.733962},{"lat":10.83809,"lng":106.734326},{"lat":10.838304,"lng":106.734754},{"lat":10.8385,"lng":106.735236},{"lat":10.838673,"lng":106.735722},{"lat":10.838817,"lng":106.73621},{"lat":10.83885,"lng":106.73633},{"lat":10.838985,"lng":106.73684},{"lat":10.83943,"lng":106.738635},{"lat":10.839648,"lng":106.739512},{"lat":10.839787,"lng":106.740002},{"lat":10.840011,"lng":106.740915},{"lat":10.840229,"lng":106.741767},{"lat":10.840395,"lng":106.742333},{"lat":10.840422,"lng":106.74241},{"lat":10.84053,"lng":106.74271},{"lat":10.84063,"lng":106.742931},{"lat":10.840907,"lng":106.743535},{"lat":10.841037,"lng":106.743762},{"lat":10.841082,"lng":106.74383},{"lat":10.841119,"lng":106.743883},{"lat":10.841195,"lng":106.743986},{"lat":10.841398,"lng":106.744241},{"lat":10.841547,"lng":106.744411},{"lat":10.84174,"lng":106.744614},{"lat":10.842174,"lng":106.745007},{"lat":10.842861,"lng":106.745484},{"lat":10.843656,"lng":106.745892},{"lat":10.843987,"lng":106.746037},{"lat":10.844216,"lng":106.746146},{"lat":10.845049,"lng":106.746578},{"lat":10.845998,"lng":106.74707},{"lat":10.846063,"lng":106.747114},{"lat":10.846349,"lng":106.747275},{"lat":10.846509,"lng":106.747366},{"lat":10.846897,"lng":106.747587},{"lat":10.847376,"lng":106.747856},{"lat":10.848067,"lng":106.748252},{"lat":10.848114,"lng":106.748283},{"lat":10.848723,"lng":106.748637},{"lat":10.850463,"lng":106.749648},{"lat":10.851344,"lng":106.750157},{"lat":10.85207,"lng":106.750604},{"lat":10.852551,"lng":106.750873},{"lat":10.852676,"lng":106.750943},{"lat":10.852964,"lng":106.751103},{"lat":10.853293,"lng":106.75131},{"lat":10.853376,"lng":106.751366},{"lat":10.853444,"lng":106.751401},{"lat":10.853595,"lng":106.7515},{"lat":10.853706,"lng":106.751568},{"lat":10.85409,"lng":106.751746},{"lat":10.854283,"lng":106.75182},{"lat":10.854475,"lng":106.751863},{"lat":10.854746,"lng":106.751928},{"lat":10.855042,"lng":106.751963},{"lat":10.855388,"lng":106.751986},{"lat":10.855919,"lng":106.751986},{"lat":10.857281,"lng":106.752007},{"lat":10.858314,"lng":106.752024},{"lat":10.858542,"lng":106.752038},{"lat":10.858675,"lng":106.752047},{"lat":10.858955,"lng":106.752087},{"lat":10.859123,"lng":106.752129},{"lat":10.859277,"lng":106.752171},{"lat":10.859462,"lng":106.752253},{"lat":10.859647,"lng":106.752353},{"lat":10.859892,"lng":106.75253},{"lat":10.860754,"lng":106.753283},{"lat":10.86093,"lng":106.753437},{"lat":10.862072,"lng":106.754436},{"lat":10.862133,"lng":106.754495}],"waypoints":[{"lat":10.83083,"lng":106.724855},{"lat":10.862133,"lng":106.754495}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":10.83083,"lng":106.724855,"type":"start","cutoff":"06:00"},{"id":"cp-2.5","name":"Trạm tiếp nước 2.5km","km":2.5,"lat":10.837213,"lng":106.732887,"type":"water"},{"id":"cp-5","name":"Checkpoint 5km","km":5.0,"lat":10.841037,"lng":106.743762,"type":"cp"},{"id":"cp-7.5","name":"Trạm tiếp nước 7.5km","km":7.5,"lat":10.852676,"lng":106.750943,"type":"water"},{"id":"cp-10","name":"Vạch đích 10km","km":10.0,"lat":10.862133,"lng":106.754495,"type":"finish","cutoff":"12:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', 'd1000001-0001-4000-8000-000000000010', 'cp-0', 'Xuất phát', 0, 10.83083, 106.724855, 'Start', '06:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '4717d387-e3ac-594a-b8ee-e3327738ae94', 'd1000001-0001-4000-8000-000000000010', 'cp-2.5', 'Trạm tiếp nước 2.5km', 2.5, 10.837213, 106.732887, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '1944cc85-7c10-5156-badc-1efbf71d4313', 'd1000001-0001-4000-8000-000000000010', 'cp-5', 'Checkpoint 5km', 5.0, 10.841037, 106.743762, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'ddf7e493-2b44-5a51-8817-a7bd95fba7c7', 'd1000001-0001-4000-8000-000000000010', 'cp-7.5', 'Trạm tiếp nước 7.5km', 7.5, 10.852676, 106.750943, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '62146217-9630-5bab-b5c6-b77594cfbe73', 'd1000001-0001-4000-8000-000000000010', 'cp-10', 'Vạch đích 10km', 10.0, 10.862133, 106.754495, 'Finish', '12:30', NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd1000001-0001-4000-8000-000000000021', 'd1000001-0000-4000-8000-000000000001', 'HM', '21KM Half Marathon', 21.1, 300, 0, 1600000.00, 'VND', '#8B5CF6',
  '{}'::jsonb, TIME '05:00:00', TIME '12:30:00', '21', 901, 1200, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '291647e2-4dfb-5994-a620-1aebdc68b121', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', '21KM Half Marathon', 21.1, $j${"title":"21KM Half Marathon","distanceId":"d1000001-0001-4000-8000-000000000021","distanceKm":21.1,"polyline":[{"lat":21.069733,"lng":106.077021},{"lat":21.068646,"lng":106.078166},{"lat":21.068222,"lng":106.078574},{"lat":21.067515,"lng":106.079179},{"lat":21.067303,"lng":106.079394},{"lat":21.066523,"lng":106.080273},{"lat":21.066476,"lng":106.080328},{"lat":21.066456,"lng":106.080349},{"lat":21.06624,"lng":106.080558},{"lat":21.065794,"lng":106.08101},{"lat":21.065683,"lng":106.081146},{"lat":21.065564,"lng":106.081292},{"lat":21.065455,"lng":106.081467},{"lat":21.065389,"lng":106.081604},{"lat":21.065355,"lng":106.081759},{"lat":21.06532,"lng":106.081951},{"lat":21.065291,"lng":106.082263},{"lat":21.065145,"lng":106.083864},{"lat":21.065124,"lng":106.084303},{"lat":21.065133,"lng":106.084458},{"lat":21.065284,"lng":106.085725},{"lat":21.065288,"lng":106.085787},{"lat":21.065342,"lng":106.086502},{"lat":21.065361,"lng":106.086615},{"lat":21.065371,"lng":106.086676},{"lat":21.0654,"lng":106.086916},{"lat":21.065439,"lng":106.087303},{"lat":21.065499,"lng":106.087642},{"lat":21.06552,"lng":106.087748},{"lat":21.065553,"lng":106.087886},{"lat":21.065603,"lng":106.088009},{"lat":21.065656,"lng":106.088125},{"lat":21.065753,"lng":106.088291},{"lat":21.065829,"lng":106.088422},{"lat":21.065947,"lng":106.088588},{"lat":21.066047,"lng":106.088705},{"lat":21.066113,"lng":106.08877},{"lat":21.066231,"lng":106.0889},{"lat":21.066347,"lng":106.089076},{"lat":21.0664,"lng":106.089198},{"lat":21.066411,"lng":106.089229},{"lat":21.066433,"lng":106.089291},{"lat":21.066457,"lng":106.089384},{"lat":21.066471,"lng":106.089463},{"lat":21.066491,"lng":106.089613},{"lat":21.066492,"lng":106.089759},{"lat":21.066464,"lng":106.090183},{"lat":21.066413,"lng":106.090824},{"lat":21.066346,"lng":106.091611},{"lat":21.066258,"lng":106.092759},{"lat":21.06625,"lng":106.093059},{"lat":21.066282,"lng":106.093315},{"lat":21.066342,"lng":106.093638},{"lat":21.066435,"lng":106.094015},{"lat":21.066662,"lng":106.094776},{"lat":21.066746,"lng":106.095085},{"lat":21.066779,"lng":106.095203},{"lat":21.066804,"lng":106.095308},{"lat":21.066815,"lng":106.095354},{"lat":21.066951,"lng":106.095918},{"lat":21.067723,"lng":106.098683},{"lat":21.067891,"lng":106.099359},{"lat":21.068076,"lng":106.10009},{"lat":21.068418,"lng":106.101448},{"lat":21.068832,"lng":106.102891},{"lat":21.068844,"lng":106.102932},{"lat":21.069952,"lng":106.106573},{"lat":21.070097,"lng":106.107048},{"lat":21.070105,"lng":106.107074},{"lat":21.070218,"lng":106.107508},{"lat":21.071114,"lng":106.110902},{"lat":21.071839,"lng":106.113382},{"lat":21.071851,"lng":106.113426},{"lat":21.072409,"lng":106.115404},{"lat":21.072618,"lng":106.11631},{"lat":21.072932,"lng":106.117785},{"lat":21.073075,"lng":106.118286},{"lat":21.073299,"lng":106.119009},{"lat":21.073329,"lng":106.119132},{"lat":21.073553,"lng":106.120401},{"lat":21.073733,"lng":106.122394},{"lat":21.073793,"lng":106.122956},{"lat":21.073855,"lng":106.123591},{"lat":21.074072,"lng":106.124517},{"lat":21.074387,"lng":106.125897},{"lat":21.074497,"lng":106.126276},{"lat":21.075371,"lng":106.129598},{"lat":21.075527,"lng":106.130665},{"lat":21.075927,"lng":106.132349},{"lat":21.07628,"lng":106.133803},{"lat":21.076387,"lng":106.134244},{"lat":21.076511,"lng":106.134928},{"lat":21.07659,"lng":106.135471},{"lat":21.076689,"lng":106.136566},{"lat":21.076799,"lng":106.137597},{"lat":21.076895,"lng":106.138568},{"lat":21.077198,"lng":106.141545},{"lat":21.077216,"lng":106.141762},{"lat":21.077228,"lng":106.141929},{"lat":21.077299,"lng":106.142563},{"lat":21.077336,"lng":106.14304},{"lat":21.077387,"lng":106.144716},{"lat":21.077388,"lng":106.145961},{"lat":21.07739,"lng":106.149504},{"lat":21.07733,"lng":106.149689},{"lat":21.077295,"lng":106.149743},{"lat":21.077241,"lng":106.149792},{"lat":21.077098,"lng":106.149844},{"lat":21.076849,"lng":106.149863},{"lat":21.076541,"lng":106.149911},{"lat":21.076402,"lng":106.149962},{"lat":21.076277,"lng":106.150019},{"lat":21.076217,"lng":106.150049},{"lat":21.076152,"lng":106.150079},{"lat":21.076083,"lng":106.15013},{"lat":21.076022,"lng":106.150178},{"lat":21.075949,"lng":106.150256},{"lat":21.075859,"lng":106.150435},{"lat":21.075504,"lng":106.151211},{"lat":21.075358,"lng":106.151589},{"lat":21.075237,"lng":106.152141},{"lat":21.07514,"lng":106.152549},{"lat":21.075059,"lng":106.152773},{"lat":21.074945,"lng":106.152928},{"lat":21.074811,"lng":106.153123},{"lat":21.07479,"lng":106.153206},{"lat":21.074801,"lng":106.153345},{"lat":21.074941,"lng":106.15366},{"lat":21.075018,"lng":106.153817},{"lat":21.075028,"lng":106.153892},{"lat":21.074855,"lng":106.154412},{"lat":21.074791,"lng":106.154653},{"lat":21.07472,"lng":106.155253},{"lat":21.074701,"lng":106.155474},{"lat":21.074753,"lng":106.155612},{"lat":21.074823,"lng":106.155942},{"lat":21.07471,"lng":106.15645},{"lat":21.074019,"lng":106.157735},{"lat":21.073627,"lng":106.158093},{"lat":21.072862,"lng":106.158686},{"lat":21.072652,"lng":106.158895}],"waypoints":[{"lat":21.069733,"lng":106.077021},{"lat":21.072652,"lng":106.158895}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":21.069733,"lng":106.077021,"type":"start","cutoff":"05:00"},{"id":"cp-4.22","name":"Trạm tiếp nước 4.22km","km":4.22,"lat":21.06552,"lng":106.087748,"type":"water"},{"id":"cp-8.44","name":"Checkpoint 8.44km","km":8.44,"lat":21.066779,"lng":106.095203,"type":"cp"},{"id":"cp-12.66","name":"Trạm tiếp nước 12.66km","km":12.66,"lat":21.074387,"lng":106.125897,"type":"water"},{"id":"cp-16.88","name":"Checkpoint 16.88km","km":16.88,"lat":21.076217,"lng":106.150049,"type":"cp"},{"id":"cp-21.1","name":"Vạch đích 21.1km","km":21.1,"lat":21.072652,"lng":106.158895,"type":"finish","cutoff":"12:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '035f5e75-eec0-5f77-a39b-6bbc269dbf8d', 'd1000001-0001-4000-8000-000000000021', 'cp-0', 'Xuất phát', 0, 21.069733, 106.077021, 'Start', '05:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '6cd88337-95c9-5b58-a44b-1ddf62e4d9da', 'd1000001-0001-4000-8000-000000000021', 'cp-4.22', 'Trạm tiếp nước 4.22km', 4.22, 21.06552, 106.087748, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '7c2e869c-1bfd-5398-825f-7aaa4a4eff09', 'd1000001-0001-4000-8000-000000000021', 'cp-8.44', 'Checkpoint 8.44km', 8.44, 21.066779, 106.095203, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'a9a9e961-0d2c-5f0a-be02-b8b321ec0bbe', 'd1000001-0001-4000-8000-000000000021', 'cp-12.66', 'Trạm tiếp nước 12.66km', 12.66, 21.074387, 106.125897, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '78709481-9c81-5882-abe1-9089c6643d76', 'd1000001-0001-4000-8000-000000000021', 'cp-16.88', 'Checkpoint 16.88km', 16.88, 21.076217, 106.150049, 'Aid', NULL, NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '284d1be3-ab73-5b76-84b8-a047ee9d632f', 'd1000001-0001-4000-8000-000000000021', 'cp-21.1', 'Vạch đích 21.1km', 21.1, 21.072652, 106.158895, 'Finish', '12:30', NULL, 6
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd2000002-0002-4000-8000-000000000005', 'd2000002-0000-4000-8000-000000000002', '5KM', '5KM Heritage Run', 5.0, 400, 0, 600000.00, 'VND', '#10B981',
  '{}'::jsonb, TIME '06:30:00', TIME '08:30:00', '5', 1, 400, true, TIMESTAMPTZ '2026-11-30T08:00:00+00'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '7a72b0fd-1c63-5a17-9ef8-50bb3cae434a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '5KM Heritage Run', 5.0, $j${"title":"5KM Heritage Run","distanceId":"d2000002-0002-4000-8000-000000000005","distanceKm":5.0,"polyline":[{"lat":11.9702,"lng":108.4487},{"lat":11.9665,"lng":108.4495},{"lat":11.9612,"lng":108.4472},{"lat":11.9554,"lng":108.4451},{"lat":11.9498,"lng":108.444},{"lat":11.9442,"lng":108.4468},{"lat":11.941,"lng":108.4519},{"lat":11.9425,"lng":108.4578},{"lat":11.9469,"lng":108.4601},{"lat":11.9522,"lng":108.4565},{"lat":11.9579,"lng":108.453},{"lat":11.9648,"lng":108.4508},{"lat":11.9702,"lng":108.4487}],"waypoints":[{"lat":11.9702,"lng":108.4487},{"lat":11.9702,"lng":108.4487}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":11.9702,"lng":108.4487,"type":"start","cutoff":"06:30"},{"id":"cp-1.667","name":"Trạm tiếp nước 1.667km","km":1.667,"lat":11.9498,"lng":108.444,"type":"water"},{"id":"cp-3.333","name":"Checkpoint 3.333km","km":3.333,"lat":11.9469,"lng":108.4601,"type":"cp"},{"id":"cp-5","name":"Vạch đích 5km","km":5.0,"lat":11.9702,"lng":108.4487,"type":"finish","cutoff":"08:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', 'd2000002-0002-4000-8000-000000000005', 'cp-0', 'Xuất phát', 0, 11.9702, 108.4487, 'Start', '06:30', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', 'd2000002-0002-4000-8000-000000000005', 'cp-1.667', 'Trạm tiếp nước 1.667km', 1.667, 11.9498, 108.444, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '8e86a8d6-f840-5770-a822-e0e3ef0191b4', 'd2000002-0002-4000-8000-000000000005', 'cp-3.333', 'Checkpoint 3.333km', 3.333, 11.9469, 108.4601, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', 'd2000002-0002-4000-8000-000000000005', 'cp-5', 'Vạch đích 5km', 5.0, 11.9702, 108.4487, 'Finish', '08:30', NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd2000002-0002-4000-8000-000000000010', 'd2000002-0000-4000-8000-000000000002', '10KM', '10KM Pine Trail', 10.0, 500, 0, 1100000.00, 'VND', '#F97316',
  '{}'::jsonb, TIME '06:00:00', TIME '09:00:00', '10', 401, 900, true, TIMESTAMPTZ '2026-11-30T08:00:00+00'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'a5cf0ed2-22cb-5389-a484-9000db484fb6', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '10KM Pine Trail', 10.0, $j${"title":"10KM Pine Trail","distanceId":"d2000002-0002-4000-8000-000000000010","distanceKm":10.0,"polyline":[{"lat":11.9702,"lng":108.4487},{"lat":11.9665,"lng":108.4495},{"lat":11.9612,"lng":108.4472},{"lat":11.9554,"lng":108.4451},{"lat":11.9498,"lng":108.444},{"lat":11.9442,"lng":108.4468},{"lat":11.941,"lng":108.4519},{"lat":11.9425,"lng":108.4578},{"lat":11.9469,"lng":108.4601},{"lat":11.9522,"lng":108.4565},{"lat":11.9579,"lng":108.453},{"lat":11.9648,"lng":108.4508},{"lat":11.9702,"lng":108.4487}],"waypoints":[{"lat":11.9702,"lng":108.4487},{"lat":11.9702,"lng":108.4487}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":11.9702,"lng":108.4487,"type":"start","cutoff":"06:00"},{"id":"cp-2.5","name":"Trạm tiếp nước 2.5km","km":2.5,"lat":11.9554,"lng":108.4451,"type":"water"},{"id":"cp-5","name":"Checkpoint 5km","km":5.0,"lat":11.941,"lng":108.4519,"type":"cp"},{"id":"cp-7.5","name":"Trạm tiếp nước 7.5km","km":7.5,"lat":11.9522,"lng":108.4565,"type":"water"},{"id":"cp-10","name":"Vạch đích 10km","km":10.0,"lat":11.9702,"lng":108.4487,"type":"finish","cutoff":"09:00"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'b1609528-1d84-54dd-af20-38e9325f24aa', 'd2000002-0002-4000-8000-000000000010', 'cp-0', 'Xuất phát', 0, 11.9702, 108.4487, 'Start', '06:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '39c09932-580a-5754-a82d-7f192ced4222', 'd2000002-0002-4000-8000-000000000010', 'cp-2.5', 'Trạm tiếp nước 2.5km', 2.5, 11.9554, 108.4451, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '69b5a49b-4332-534a-a0de-ecfe8c209c3c', 'd2000002-0002-4000-8000-000000000010', 'cp-5', 'Checkpoint 5km', 5.0, 11.941, 108.4519, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '0a5952e5-ee94-583b-b1f9-e8513da38f6f', 'd2000002-0002-4000-8000-000000000010', 'cp-7.5', 'Trạm tiếp nước 7.5km', 7.5, 11.9522, 108.4565, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '9c377f32-8445-5d4e-b6ff-4fb5e6650276', 'd2000002-0002-4000-8000-000000000010', 'cp-10', 'Vạch đích 10km', 10.0, 11.9702, 108.4487, 'Finish', '09:00', NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd2000002-0002-4000-8000-000000000021', 'd2000002-0000-4000-8000-000000000002', 'HM', '21KM Half Marathon', 21.1, 350, 0, 1600000.00, 'VND', '#8B5CF6',
  '{}'::jsonb, TIME '05:30:00', TIME '09:30:00', '21', 901, 1250, true, TIMESTAMPTZ '2026-11-30T08:00:00+00'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2659ba85-712b-5311-9633-b7a76751bd28', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', '21KM Half Marathon', 21.1, $j${"title":"21KM Half Marathon","distanceId":"d2000002-0002-4000-8000-000000000021","distanceKm":21.1,"polyline":[{"lat":11.9702,"lng":108.4487},{"lat":11.9665,"lng":108.4495},{"lat":11.9612,"lng":108.4472},{"lat":11.9554,"lng":108.4451},{"lat":11.9498,"lng":108.444},{"lat":11.9442,"lng":108.4468},{"lat":11.941,"lng":108.4519},{"lat":11.9425,"lng":108.4578},{"lat":11.9469,"lng":108.4601},{"lat":11.9522,"lng":108.4565},{"lat":11.9579,"lng":108.453},{"lat":11.9648,"lng":108.4508},{"lat":11.9702,"lng":108.4487}],"waypoints":[{"lat":11.9702,"lng":108.4487},{"lat":11.9702,"lng":108.4487}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":11.9702,"lng":108.4487,"type":"start","cutoff":"05:30"},{"id":"cp-4.22","name":"Trạm tiếp nước 4.22km","km":4.22,"lat":11.9612,"lng":108.4472,"type":"water"},{"id":"cp-8.44","name":"Checkpoint 8.44km","km":8.44,"lat":11.9442,"lng":108.4468,"type":"cp"},{"id":"cp-12.66","name":"Trạm tiếp nước 12.66km","km":12.66,"lat":11.9425,"lng":108.4578,"type":"water"},{"id":"cp-16.88","name":"Checkpoint 16.88km","km":16.88,"lat":11.9579,"lng":108.453,"type":"cp"},{"id":"cp-21.1","name":"Vạch đích 21.1km","km":21.1,"lat":11.9702,"lng":108.4487,"type":"finish","cutoff":"09:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '172e4ed4-db89-5761-ad6f-7292d06d9c04', 'd2000002-0002-4000-8000-000000000021', 'cp-0', 'Xuất phát', 0, 11.9702, 108.4487, 'Start', '05:30', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '695a563e-e84f-5ad8-8819-d879a83c2365', 'd2000002-0002-4000-8000-000000000021', 'cp-4.22', 'Trạm tiếp nước 4.22km', 4.22, 11.9612, 108.4472, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'b5f2db8a-4385-5410-8598-63e306c50a97', 'd2000002-0002-4000-8000-000000000021', 'cp-8.44', 'Checkpoint 8.44km', 8.44, 11.9442, 108.4468, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'cfbbc51d-6d5f-5063-be9c-4d138f47316c', 'd2000002-0002-4000-8000-000000000021', 'cp-12.66', 'Trạm tiếp nước 12.66km', 12.66, 11.9425, 108.4578, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'cdf27f28-6e68-5fd1-9595-17956d57fffe', 'd2000002-0002-4000-8000-000000000021', 'cp-16.88', 'Checkpoint 16.88km', 16.88, 11.9579, 108.453, 'Aid', NULL, NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'a44f460d-fe73-540c-853c-52a3ee9fb5e0', 'd2000002-0002-4000-8000-000000000021', 'cp-21.1', 'Vạch đích 21.1km', 21.1, 11.9702, 108.4487, 'Finish', '09:30', NULL, 6
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd2000002-0002-4000-8000-000000000042', 'd2000002-0000-4000-8000-000000000002', 'FM', '42KM Full Marathon', 42.195, 250, 0, 2200000.00, 'VND', '#EF4444',
  '{}'::jsonb, TIME '05:00:00', TIME '11:30:00', '42', 1251, 1500, true, TIMESTAMPTZ '2026-11-30T08:00:00+00'
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '5ab138ff-9958-5baf-806e-d3e8940f9651', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '42KM Full Marathon', 42.195, $j${"title":"42KM Full Marathon","distanceId":"d2000002-0002-4000-8000-000000000042","distanceKm":42.195,"polyline":[{"lat":11.9702,"lng":108.4487},{"lat":11.9665,"lng":108.4495},{"lat":11.9612,"lng":108.4472},{"lat":11.9554,"lng":108.4451},{"lat":11.9498,"lng":108.444},{"lat":11.9442,"lng":108.4468},{"lat":11.941,"lng":108.4519},{"lat":11.9425,"lng":108.4578},{"lat":11.9469,"lng":108.4601},{"lat":11.9522,"lng":108.4565},{"lat":11.9579,"lng":108.453},{"lat":11.9648,"lng":108.4508},{"lat":11.9702,"lng":108.4487}],"waypoints":[{"lat":11.9702,"lng":108.4487},{"lat":11.9702,"lng":108.4487}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":11.9702,"lng":108.4487,"type":"start","cutoff":"05:00"},{"id":"cp-7.032","name":"Trạm tiếp nước 7.032km","km":7.032,"lat":11.9612,"lng":108.4472,"type":"water"},{"id":"cp-14.065","name":"Checkpoint 14.065km","km":14.065,"lat":11.9498,"lng":108.444,"type":"cp"},{"id":"cp-21.098","name":"Trạm tiếp nước 21.098km","km":21.098,"lat":11.941,"lng":108.4519,"type":"water"},{"id":"cp-28.13","name":"Checkpoint 28.13km","km":28.13,"lat":11.9469,"lng":108.4601,"type":"cp"},{"id":"cp-35.163","name":"Trạm tiếp nước 35.163km","km":35.163,"lat":11.9579,"lng":108.453,"type":"water"},{"id":"cp-42.195","name":"Vạch đích 42.195km","km":42.195,"lat":11.9702,"lng":108.4487,"type":"finish","cutoff":"11:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '229ce299-70f9-5d43-8cea-eac6f3fd6a6c', 'd2000002-0002-4000-8000-000000000042', 'cp-0', 'Xuất phát', 0, 11.9702, 108.4487, 'Start', '05:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '6baa903b-66aa-59c4-a81e-c5386b4036fa', 'd2000002-0002-4000-8000-000000000042', 'cp-7.032', 'Trạm tiếp nước 7.032km', 7.032, 11.9612, 108.4472, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e0a1b195-7164-5ee8-9dd9-086d5a94f5f5', 'd2000002-0002-4000-8000-000000000042', 'cp-14.065', 'Checkpoint 14.065km', 14.065, 11.9498, 108.444, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '5acbbef1-4925-5325-bc17-3c5b86f16027', 'd2000002-0002-4000-8000-000000000042', 'cp-21.098', 'Trạm tiếp nước 21.098km', 21.098, 11.941, 108.4519, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '70c8d367-f03e-5781-9046-6872d482d801', 'd2000002-0002-4000-8000-000000000042', 'cp-28.13', 'Checkpoint 28.13km', 28.13, 11.9469, 108.4601, 'Aid', NULL, NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '015cb928-5744-5736-b694-0c8978c97658', 'd2000002-0002-4000-8000-000000000042', 'cp-35.163', 'Trạm tiếp nước 35.163km', 35.163, 11.9579, 108.453, 'Water', NULL, NULL, 6
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'f9448951-9cbe-58d8-93a4-38f267e4a01d', 'd2000002-0002-4000-8000-000000000042', 'cp-42.195', 'Vạch đích 42.195km', 42.195, 11.9702, 108.4487, 'Finish', '11:30', NULL, 7
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd3000003-0003-4000-8000-000000000005', 'd3000003-0000-4000-8000-000000000003', '5KM', '5KM Night Spark', 5.0, 500, 0, 390000.00, 'VND', '#F97316',
  '{}'::jsonb, TIME '20:00:00', TIME '21:30:00', '5', 1, 500, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '789dd251-412d-564f-b12f-21c4b577a72c', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000005', '5KM Night Spark', 5.0, $j${"title":"5KM Night Spark","distanceId":"d3000003-0003-4000-8000-000000000005","distanceKm":5.0,"polyline":[{"lat":10.865929,"lng":106.800305},{"lat":10.865804,"lng":106.800095},{"lat":10.865494,"lng":106.800312},{"lat":10.86498,"lng":106.799436},{"lat":10.864497,"lng":106.798626},{"lat":10.86445,"lng":106.798545},{"lat":10.86309,"lng":106.796211},{"lat":10.862776,"lng":106.795696},{"lat":10.862728,"lng":106.795619},{"lat":10.862636,"lng":106.795468},{"lat":10.862562,"lng":106.795345},{"lat":10.86251,"lng":106.795259},{"lat":10.862313,"lng":106.794921},{"lat":10.862293,"lng":106.794871},{"lat":10.86223,"lng":106.794715},{"lat":10.862135,"lng":106.794549},{"lat":10.862112,"lng":106.794509},{"lat":10.861749,"lng":106.793967},{"lat":10.861396,"lng":106.793385},{"lat":10.861159,"lng":106.792993},{"lat":10.860912,"lng":106.792568},{"lat":10.860804,"lng":106.792385},{"lat":10.860708,"lng":106.792222},{"lat":10.860405,"lng":106.791708},{"lat":10.859836,"lng":106.790743},{"lat":10.859536,"lng":106.790241},{"lat":10.858248,"lng":106.788039},{"lat":10.858146,"lng":106.787872},{"lat":10.858066,"lng":106.787742},{"lat":10.8579,"lng":106.787464},{"lat":10.857526,"lng":106.786874},{"lat":10.857126,"lng":106.786187},{"lat":10.856816,"lng":106.785661},{"lat":10.856575,"lng":106.785255},{"lat":10.854038,"lng":106.780969},{"lat":10.853832,"lng":106.780615},{"lat":10.85372,"lng":106.780423},{"lat":10.852421,"lng":106.778284},{"lat":10.852355,"lng":106.77815},{"lat":10.851583,"lng":106.776862},{"lat":10.851407,"lng":106.776593},{"lat":10.85101,"lng":106.77599},{"lat":10.850601,"lng":106.775642},{"lat":10.85044,"lng":106.775431},{"lat":10.84989,"lng":106.774787},{"lat":10.849575,"lng":106.774413},{"lat":10.849187,"lng":106.774038},{"lat":10.848548,"lng":106.773482},{"lat":10.848253,"lng":106.773265},{"lat":10.847879,"lng":106.773017},{"lat":10.84614,"lng":106.772026},{"lat":10.845759,"lng":106.771807},{"lat":10.84539,"lng":106.77147},{"lat":10.844393,"lng":106.770878},{"lat":10.844051,"lng":106.770686},{"lat":10.843996,"lng":106.770566},{"lat":10.842626,"lng":106.769778},{"lat":10.841287,"lng":106.769007},{"lat":10.840698,"lng":106.768701},{"lat":10.839291,"lng":106.767897},{"lat":10.83911,"lng":106.767784},{"lat":10.838936,"lng":106.767681},{"lat":10.837118,"lng":106.76662},{"lat":10.837034,"lng":106.766573}],"waypoints":[{"lat":10.865929,"lng":106.800305},{"lat":10.837034,"lng":106.766573}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":10.865929,"lng":106.800305,"type":"start","cutoff":"20:00"},{"id":"cp-2.5","name":"Trạm tiếp nước 2.5km","km":2.5,"lat":10.856816,"lng":106.785661,"type":"water"},{"id":"cp-5","name":"Vạch đích 5km","km":5.0,"lat":10.837034,"lng":106.766573,"type":"finish","cutoff":"21:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'd0000002-0000-4000-8000-000000000001', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '67cb8c9a-6e0f-57d2-9c89-573efb3aee75', 'd3000003-0003-4000-8000-000000000005', 'cp-0', 'Xuất phát', 0, 10.865929, 106.800305, 'Start', '20:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'c01d61f7-c05c-5b64-9148-a6d3cd979c85', 'd3000003-0003-4000-8000-000000000005', 'cp-2.5', 'Trạm tiếp nước 2.5km', 2.5, 10.856816, 106.785661, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '5dddf126-b98c-5775-b142-9d2b7717ac19', 'd3000003-0003-4000-8000-000000000005', 'cp-5', 'Vạch đích 5km', 5.0, 10.837034, 106.766573, 'Finish', '21:30', NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd3000003-0003-4000-8000-000000000010', 'd3000003-0000-4000-8000-000000000003', '10KM', '10KM Saigon River', 10.0, 500, 0, 590000.00, 'VND', '#3B82F6',
  '{}'::jsonb, TIME '19:30:00', TIME '21:45:00', '10', 501, 1000, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '7d9a9680-e764-5fe0-b1e4-6a5c1498909b', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000010', '10KM Saigon River', 10.0, $j${"title":"10KM Saigon River","distanceId":"d3000003-0003-4000-8000-000000000010","distanceKm":10.0,"polyline":[{"lat":10.83083,"lng":106.724855},{"lat":10.831141,"lng":106.725239},{"lat":10.831693,"lng":106.725917},{"lat":10.831924,"lng":106.726208},{"lat":10.832261,"lng":106.726592},{"lat":10.832714,"lng":106.727158},{"lat":10.832878,"lng":106.727334},{"lat":10.833178,"lng":106.727673},{"lat":10.833293,"lng":106.727803},{"lat":10.833913,"lng":106.728571},{"lat":10.834461,"lng":106.729251},{"lat":10.835089,"lng":106.730045},{"lat":10.835231,"lng":106.730206},{"lat":10.835894,"lng":106.731004},{"lat":10.836678,"lng":106.732},{"lat":10.836801,"lng":106.732157},{"lat":10.837087,"lng":106.73257},{"lat":10.837138,"lng":106.732636},{"lat":10.8372,"lng":106.732731},{"lat":10.837192,"lng":106.732755},{"lat":10.837186,"lng":106.732781},{"lat":10.837185,"lng":106.732801},{"lat":10.837186,"lng":106.732816},{"lat":10.837188,"lng":106.732831},{"lat":10.837192,"lng":106.732846},{"lat":10.837198,"lng":106.73286},{"lat":10.837205,"lng":106.732874},{"lat":10.837213,"lng":106.732887},{"lat":10.837223,"lng":106.732899},{"lat":10.837234,"lng":106.732909},{"lat":10.837245,"lng":106.732919},{"lat":10.837258,"lng":106.732927},{"lat":10.837272,"lng":106.732934},{"lat":10.837342,"lng":106.733051},{"lat":10.837425,"lng":106.733094},{"lat":10.837665,"lng":106.733508},{"lat":10.837916,"lng":106.733962},{"lat":10.83809,"lng":106.734326},{"lat":10.838304,"lng":106.734754},{"lat":10.8385,"lng":106.735236},{"lat":10.838673,"lng":106.735722},{"lat":10.838817,"lng":106.73621},{"lat":10.83885,"lng":106.73633},{"lat":10.838985,"lng":106.73684},{"lat":10.83943,"lng":106.738635},{"lat":10.839648,"lng":106.739512},{"lat":10.839787,"lng":106.740002},{"lat":10.840011,"lng":106.740915},{"lat":10.840229,"lng":106.741767},{"lat":10.840395,"lng":106.742333},{"lat":10.840422,"lng":106.74241},{"lat":10.84053,"lng":106.74271},{"lat":10.84063,"lng":106.742931},{"lat":10.840907,"lng":106.743535},{"lat":10.841037,"lng":106.743762},{"lat":10.841082,"lng":106.74383},{"lat":10.841119,"lng":106.743883},{"lat":10.841195,"lng":106.743986},{"lat":10.841398,"lng":106.744241},{"lat":10.841547,"lng":106.744411},{"lat":10.84174,"lng":106.744614},{"lat":10.842174,"lng":106.745007},{"lat":10.842861,"lng":106.745484},{"lat":10.843656,"lng":106.745892},{"lat":10.843987,"lng":106.746037},{"lat":10.844216,"lng":106.746146},{"lat":10.845049,"lng":106.746578},{"lat":10.845998,"lng":106.74707},{"lat":10.846063,"lng":106.747114},{"lat":10.846349,"lng":106.747275},{"lat":10.846509,"lng":106.747366},{"lat":10.846897,"lng":106.747587},{"lat":10.847376,"lng":106.747856},{"lat":10.848067,"lng":106.748252},{"lat":10.848114,"lng":106.748283},{"lat":10.848723,"lng":106.748637},{"lat":10.850463,"lng":106.749648},{"lat":10.851344,"lng":106.750157},{"lat":10.85207,"lng":106.750604},{"lat":10.852551,"lng":106.750873},{"lat":10.852676,"lng":106.750943},{"lat":10.852964,"lng":106.751103},{"lat":10.853293,"lng":106.75131},{"lat":10.853376,"lng":106.751366},{"lat":10.853444,"lng":106.751401},{"lat":10.853595,"lng":106.7515},{"lat":10.853706,"lng":106.751568},{"lat":10.85409,"lng":106.751746},{"lat":10.854283,"lng":106.75182},{"lat":10.854475,"lng":106.751863},{"lat":10.854746,"lng":106.751928},{"lat":10.855042,"lng":106.751963},{"lat":10.855388,"lng":106.751986},{"lat":10.855919,"lng":106.751986},{"lat":10.857281,"lng":106.752007},{"lat":10.858314,"lng":106.752024},{"lat":10.858542,"lng":106.752038},{"lat":10.858675,"lng":106.752047},{"lat":10.858955,"lng":106.752087},{"lat":10.859123,"lng":106.752129},{"lat":10.859277,"lng":106.752171},{"lat":10.859462,"lng":106.752253},{"lat":10.859647,"lng":106.752353},{"lat":10.859892,"lng":106.75253},{"lat":10.860754,"lng":106.753283},{"lat":10.86093,"lng":106.753437},{"lat":10.862072,"lng":106.754436},{"lat":10.862133,"lng":106.754495}],"waypoints":[{"lat":10.83083,"lng":106.724855},{"lat":10.862133,"lng":106.754495}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":10.83083,"lng":106.724855,"type":"start","cutoff":"19:30"},{"id":"cp-3.333","name":"Trạm tiếp nước 3.333km","km":3.333,"lat":10.837916,"lng":106.733962,"type":"water"},{"id":"cp-6.667","name":"Checkpoint 6.667km","km":6.667,"lat":10.846897,"lng":106.747587,"type":"cp"},{"id":"cp-10","name":"Vạch đích 10km","km":10.0,"lat":10.862133,"lng":106.754495,"type":"finish","cutoff":"21:45"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'd0000002-0000-4000-8000-000000000001', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '3ab2d0fe-bdeb-5a8e-b667-91ea01e429fc', 'd3000003-0003-4000-8000-000000000010', 'cp-0', 'Xuất phát', 0, 10.83083, 106.724855, 'Start', '19:30', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '7da2b232-16e2-5fe3-ab19-b9720a2ff268', 'd3000003-0003-4000-8000-000000000010', 'cp-3.333', 'Trạm tiếp nước 3.333km', 3.333, 10.837916, 106.733962, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e298ee0d-1545-5ccd-bc7e-8344f06dde34', 'd3000003-0003-4000-8000-000000000010', 'cp-6.667', 'Checkpoint 6.667km', 6.667, 10.846897, 106.747587, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '09d9dfd2-5742-5a51-a355-689bb8b24d7f', 'd3000003-0003-4000-8000-000000000010', 'cp-10', 'Vạch đích 10km', 10.0, 10.862133, 106.754495, 'Finish', '21:45', NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd4000004-0004-4000-8000-000000000010', 'd4000004-0000-4000-8000-000000000004', '10KM', '10KM West Lake', 10.0, 500, 0, 650000.00, 'VND', '#10B981',
  '{}'::jsonb, TIME '05:45:00', TIME '08:00:00', '10', 1, 500, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '6b121ad4-7773-566d-bae7-9fc330b7bc19', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000010', '10KM West Lake', 10.0, $j${"title":"10KM West Lake","distanceId":"d4000004-0004-4000-8000-000000000010","distanceKm":10.0,"polyline":[{"lat":21.051,"lng":105.8235},{"lat":21.0585,"lng":105.8172},{"lat":21.0668,"lng":105.8124},{"lat":21.0738,"lng":105.8179},{"lat":21.0742,"lng":105.8278},{"lat":21.0675,"lng":105.8342},{"lat":21.058,"lng":105.833},{"lat":21.051,"lng":105.8235}],"waypoints":[{"lat":21.051,"lng":105.8235},{"lat":21.051,"lng":105.8235}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":21.051,"lng":105.8235,"type":"start","cutoff":"05:45"},{"id":"cp-3.333","name":"Trạm tiếp nước 3.333km","km":3.333,"lat":21.0668,"lng":105.8124,"type":"water"},{"id":"cp-6.667","name":"Checkpoint 6.667km","km":6.667,"lat":21.0675,"lng":105.8342,"type":"cp"},{"id":"cp-10","name":"Vạch đích 10km","km":10.0,"lat":21.051,"lng":105.8235,"type":"finish","cutoff":"08:00"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'd0000002-0000-4000-8000-000000000001', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '7d266098-ccf1-580e-91cd-0609e529114c', 'd4000004-0004-4000-8000-000000000010', 'cp-0', 'Xuất phát', 0, 21.051, 105.8235, 'Start', '05:45', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '30d33426-82db-54c1-a8cd-7ccdf642364d', 'd4000004-0004-4000-8000-000000000010', 'cp-3.333', 'Trạm tiếp nước 3.333km', 3.333, 21.0668, 105.8124, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'ded8cf8d-1920-580a-897d-c4bd9554c008', 'd4000004-0004-4000-8000-000000000010', 'cp-6.667', 'Checkpoint 6.667km', 6.667, 21.0675, 105.8342, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '33727c6e-ddf8-5538-b4f3-fd558bb49535', 'd4000004-0004-4000-8000-000000000010', 'cp-10', 'Vạch đích 10km', 10.0, 21.051, 105.8235, 'Finish', '08:00', NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd4000004-0004-4000-8000-000000000021', 'd4000004-0000-4000-8000-000000000004', 'HM', '21KM Half Marathon', 21.1, 500, 0, 1150000.00, 'VND', '#F97316',
  '{}'::jsonb, TIME '05:15:00', TIME '09:00:00', '21', 501, 1000, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '3d85ce2a-d415-5e51-a081-17586d7a805e', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000021', '21KM Half Marathon', 21.1, $j${"title":"21KM Half Marathon","distanceId":"d4000004-0004-4000-8000-000000000021","distanceKm":21.1,"polyline":[{"lat":21.051,"lng":105.8235},{"lat":21.0585,"lng":105.8172},{"lat":21.0668,"lng":105.8124},{"lat":21.0738,"lng":105.8179},{"lat":21.0742,"lng":105.8278},{"lat":21.0675,"lng":105.8342},{"lat":21.058,"lng":105.833},{"lat":21.051,"lng":105.8235}],"waypoints":[{"lat":21.051,"lng":105.8235},{"lat":21.051,"lng":105.8235}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":21.051,"lng":105.8235,"type":"start","cutoff":"05:15"},{"id":"cp-5.275","name":"Trạm tiếp nước 5.275km","km":5.275,"lat":21.0668,"lng":105.8124,"type":"water"},{"id":"cp-10.55","name":"Checkpoint 10.55km","km":10.55,"lat":21.0742,"lng":105.8278,"type":"cp"},{"id":"cp-15.825","name":"Trạm tiếp nước 15.825km","km":15.825,"lat":21.0675,"lng":105.8342,"type":"water"},{"id":"cp-21.1","name":"Vạch đích 21.1km","km":21.1,"lat":21.051,"lng":105.8235,"type":"finish","cutoff":"09:00"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'd0000002-0000-4000-8000-000000000001', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '9c318109-f4a3-517b-9578-be21568086b2', 'd4000004-0004-4000-8000-000000000021', 'cp-0', 'Xuất phát', 0, 21.051, 105.8235, 'Start', '05:15', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '7c59c20a-5dd6-5cc2-a5fa-3acd9bedf8e5', 'd4000004-0004-4000-8000-000000000021', 'cp-5.275', 'Trạm tiếp nước 5.275km', 5.275, 21.0668, 105.8124, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '01b3d167-8d18-5748-b3b6-fa85735d2e1d', 'd4000004-0004-4000-8000-000000000021', 'cp-10.55', 'Checkpoint 10.55km', 10.55, 21.0742, 105.8278, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '3766585a-6c1e-55a4-a97e-4f3c77d1cc3f', 'd4000004-0004-4000-8000-000000000021', 'cp-15.825', 'Trạm tiếp nước 15.825km', 15.825, 21.0675, 105.8342, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e8a9294b-77bb-5903-b570-1b9dcde3ce63', 'd4000004-0004-4000-8000-000000000021', 'cp-21.1', 'Vạch đích 21.1km', 21.1, 21.051, 105.8235, 'Finish', '09:00', NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd5000005-0005-4000-8000-000000000021', 'd5000005-0000-4000-8000-000000000005', 'HM', '21KM Han River', 21.1, 800, 0, 1100000.00, 'VND', '#0EA5E9',
  '{}'::jsonb, TIME '05:00:00', TIME '08:30:00', '21', 1, 800, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2fbbaba0-6b33-5c17-a5f3-46210ad0c7cd', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000021', '21KM Han River', 21.1, $j${"title":"21KM Han River","distanceId":"d5000005-0005-4000-8000-000000000021","distanceKm":21.1,"polyline":[{"lat":16.07,"lng":108.2463},{"lat":16.062,"lng":108.2478},{"lat":16.0535,"lng":108.2492},{"lat":16.0445,"lng":108.2504},{"lat":16.035,"lng":108.2512},{"lat":16.026,"lng":108.2518}],"waypoints":[{"lat":16.07,"lng":108.2463},{"lat":16.026,"lng":108.2518}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":16.07,"lng":108.2463,"type":"start","cutoff":"05:00"},{"id":"cp-5.275","name":"Trạm tiếp nước 5.275km","km":5.275,"lat":16.062,"lng":108.2478,"type":"water"},{"id":"cp-10.55","name":"Checkpoint 10.55km","km":10.55,"lat":16.0535,"lng":108.2492,"type":"cp"},{"id":"cp-15.825","name":"Trạm tiếp nước 15.825km","km":15.825,"lat":16.035,"lng":108.2512,"type":"water"},{"id":"cp-21.1","name":"Vạch đích 21.1km","km":21.1,"lat":16.026,"lng":108.2518,"type":"finish","cutoff":"08:30"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'c1162f94-2dac-5fd5-89b1-5699619e1171', 'd5000005-0005-4000-8000-000000000021', 'cp-0', 'Xuất phát', 0, 16.07, 108.2463, 'Start', '05:00', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'ca035510-e9aa-5205-9efc-90d8e8d0eef6', 'd5000005-0005-4000-8000-000000000021', 'cp-5.275', 'Trạm tiếp nước 5.275km', 5.275, 16.062, 108.2478, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'a573e71c-73e6-5135-b106-de7a17760a8d', 'd5000005-0005-4000-8000-000000000021', 'cp-10.55', 'Checkpoint 10.55km', 10.55, 16.0535, 108.2492, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '0990d24d-1ad5-51cd-85a9-9a53e0a282cf', 'd5000005-0005-4000-8000-000000000021', 'cp-15.825', 'Trạm tiếp nước 15.825km', 15.825, 16.035, 108.2512, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '59fe04b7-a797-5edb-9769-1a3caf097d20', 'd5000005-0005-4000-8000-000000000021', 'cp-21.1', 'Vạch đích 21.1km', 21.1, 16.026, 108.2518, 'Finish', '08:30', NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_distances (
  "Id","EventId","Type","Name","DistanceKm","Capacity","RegisteredCount","Price","Currency","Color",
  "RouteGeometryJson","StartAt","EndAt","BibPrefix","BibRangeStart","BibRangeEnd","ResultsPublished","ResultsPublishedAtUtc"
) VALUES (
  'd5000005-0005-4000-8000-000000000042', 'd5000005-0000-4000-8000-000000000005', 'FM', '42KM Son Tra Marathon', 42.195, 700, 0, 1850000.00, 'VND', '#EF4444',
  '{}'::jsonb, TIME '04:30:00', TIME '11:00:00', '42', 801, 1500, false, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name",
  "DistanceKm" = EXCLUDED."DistanceKm",
  "Price" = EXCLUDED."Price",
  "StartAt" = EXCLUDED."StartAt",
  "EndAt" = EXCLUDED."EndAt",
  "ResultsPublished" = EXCLUDED."ResultsPublished",
  "ResultsPublishedAtUtc" = EXCLUDED."ResultsPublishedAtUtc";
INSERT INTO map.race_courses (
  "Id","EventId","DistanceId","Title","DistanceKm","CourseJson","UpdatedByUserId","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '674d9bc3-4ca0-55b4-a891-f487ded7c68e', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000042', '42KM Son Tra Marathon', 42.195, $j${"title":"42KM Son Tra Marathon","distanceId":"d5000005-0005-4000-8000-000000000042","distanceKm":42.195,"polyline":[{"lat":16.07,"lng":108.2463},{"lat":16.062,"lng":108.2478},{"lat":16.0535,"lng":108.2492},{"lat":16.0445,"lng":108.2504},{"lat":16.035,"lng":108.2512},{"lat":16.026,"lng":108.2518}],"waypoints":[{"lat":16.07,"lng":108.2463},{"lat":16.026,"lng":108.2518}],"checkpoints":[{"id":"cp-0","name":"Xuất phát","km":0,"lat":16.07,"lng":108.2463,"type":"start","cutoff":"04:30"},{"id":"cp-8.439","name":"Trạm tiếp nước 8.439km","km":8.439,"lat":16.062,"lng":108.2478,"type":"water"},{"id":"cp-16.878","name":"Checkpoint 16.878km","km":16.878,"lat":16.0535,"lng":108.2492,"type":"cp"},{"id":"cp-25.317","name":"Trạm tiếp nước 25.317km","km":25.317,"lat":16.0445,"lng":108.2504,"type":"water"},{"id":"cp-33.756","name":"Checkpoint 33.756km","km":33.756,"lat":16.035,"lng":108.2512,"type":"cp"},{"id":"cp-42.195","name":"Vạch đích 42.195km","km":42.195,"lat":16.026,"lng":108.2518,"type":"finish","cutoff":"11:00"}],"updatedAt":"2026-12-09T00:00:00Z"}$j$::jsonb,
  'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-12-09T00:00:00+00'
) ON CONFLICT ("EventId", "DistanceId") DO UPDATE SET
  "CourseJson" = EXCLUDED."CourseJson",
  "UpdatedAtUtc" = NOW();
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e27b1168-6780-5d5b-b239-bbcef2b31fea', 'd5000005-0005-4000-8000-000000000042', 'cp-0', 'Xuất phát', 0, 16.07, 108.2463, 'Start', '04:30', NULL, 1
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'cdb3ad75-b340-56ee-a20c-8fdd407788b3', 'd5000005-0005-4000-8000-000000000042', 'cp-8.439', 'Trạm tiếp nước 8.439km', 8.439, 16.062, 108.2478, 'Water', NULL, NULL, 2
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'e4464c65-b7d2-5d47-8882-2fe14b66b0ee', 'd5000005-0005-4000-8000-000000000042', 'cp-16.878', 'Checkpoint 16.878km', 16.878, 16.0535, 108.2492, 'Aid', NULL, NULL, 3
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '31d00414-a2e2-56fd-8cc1-3d4e4667808a', 'd5000005-0005-4000-8000-000000000042', 'cp-25.317', 'Trạm tiếp nước 25.317km', 25.317, 16.0445, 108.2504, 'Water', NULL, NULL, 4
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  'da4d6479-511b-55cb-ba54-e2ad9f2429f8', 'd5000005-0005-4000-8000-000000000042', 'cp-33.756', 'Checkpoint 33.756km', 33.756, 16.035, 108.2512, 'Aid', NULL, NULL, 5
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_checkpoints (
  "Id","DistanceId","ExternalId","Name","Km","Lat","Lng","Type","Cutoff","Elevation","SortOrder"
) VALUES (
  '7261e6c0-32f9-5b56-bc05-d840f879e7d3', 'd5000005-0005-4000-8000-000000000042', 'cp-42.195', 'Vạch đích 42.195km', 42.195, 16.026, 108.2518, 'Finish', '11:00', NULL, 6
) ON CONFLICT ("Id") DO UPDATE SET
  "Name" = EXCLUDED."Name", "Lat" = EXCLUDED."Lat", "Lng" = EXCLUDED."Lng", "Cutoff" = EXCLUDED."Cutoff";
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'a9076987-3e80-5cce-80f0-3380d6939e52', 'd1000001-0000-4000-8000-000000000001', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '78ce49b1-4cd7-5426-ad8e-7ee944cab11e', 'd1000001-0000-4000-8000-000000000001', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'f22ed6f4-35c3-527a-936f-eb1c502cfec4', 'd1000001-0000-4000-8000-000000000001', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'abab2bc5-4205-5fd3-a03e-68ebda61b43a', 'd1000001-0000-4000-8000-000000000001', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '19b29ea5-663f-5039-85cc-57f94d7f5a85', 'd1000001-0000-4000-8000-000000000001', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '4a527458-3109-57b5-9698-fd6f10c99a5e', 'd1000001-0000-4000-8000-000000000001', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'baf8d4f0-5402-53bb-ae3f-64dc7fc4478b', 'd2000002-0000-4000-8000-000000000002', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '9ec431d2-4413-5889-bc56-374ff797be1c', 'd2000002-0000-4000-8000-000000000002', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '82d08d0c-23d2-59d5-8f39-7491bef7d78d', 'd2000002-0000-4000-8000-000000000002', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '256ea666-4617-5272-bf6a-698a533b214c', 'd2000002-0000-4000-8000-000000000002', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'b2e5670e-b6fd-5a03-ae21-86a5dfd7a64b', 'd2000002-0000-4000-8000-000000000002', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '79f7418f-2da9-518b-9564-613693bd38aa', 'd2000002-0000-4000-8000-000000000002', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '91f8b17c-6e8e-5eb9-853b-925c72ff5731', 'd3000003-0000-4000-8000-000000000003', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '4f4a9426-d116-52fc-80f6-eebd4e8a2f67', 'd3000003-0000-4000-8000-000000000003', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '0d23d6b8-1dbd-50bf-b6f5-1bb1717595d1', 'd3000003-0000-4000-8000-000000000003', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '3b157a22-e759-5aa5-a447-1451937b07f3', 'd3000003-0000-4000-8000-000000000003', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'a9d6fa0e-46db-5781-9c07-f747478c7840', 'd3000003-0000-4000-8000-000000000003', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '52535687-8ea5-5d5e-902c-a73b275d42b0', 'd3000003-0000-4000-8000-000000000003', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '66f5fe42-2c41-5581-9282-29b05da09d76', 'd4000004-0000-4000-8000-000000000004', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'c71765e2-2454-50ac-8a47-f7d8c8d105f2', 'd4000004-0000-4000-8000-000000000004', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '6d9cc02f-9a2b-5067-84d0-705c8c9ffc6d', 'd4000004-0000-4000-8000-000000000004', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '32b69c70-9389-519e-a116-9cbd2f3c757c', 'd4000004-0000-4000-8000-000000000004', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '41c9528c-aaec-5f6e-9528-21a2ae717090', 'd4000004-0000-4000-8000-000000000004', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '5ba06cb0-befd-526f-afc0-916c733be08c', 'd4000004-0000-4000-8000-000000000004', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'da02377d-a9cd-5d1b-a4b3-c843870ca123', 'd5000005-0000-4000-8000-000000000005', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'ae53956a-44d6-583c-a281-f54a1406a80d', 'd5000005-0000-4000-8000-000000000005', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '5380253b-2553-5f67-b317-fc686f61cda6', 'd5000005-0000-4000-8000-000000000005', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '48c35881-644c-5c4a-995f-eade2b1c5836', 'd5000005-0000-4000-8000-000000000005', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '03a08df4-f81b-5c2c-a1f4-ba5520662895', 'd5000005-0000-4000-8000-000000000005', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '20d005df-823e-5394-a882-2010ddbe22e7', 'd5000005-0000-4000-8000-000000000005', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '0f78d444-a1fd-5da6-8b07-60cfd25cd35c', 'c0ffeeee-0001-4000-8000-000000000001', 'official-letter', 'Công văn đề nghị cấp phép', 'Duong_Xuan_Dieu_Le_Thanh_Phuc_01_40.JPG', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051802-2e944fcd33484b5b8304a45cbc4c7d59.JPG', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '411355ff-fb76-5c4d-b9ae-a4084529bfa8', 'c0ffeeee-0001-4000-8000-000000000001', 'security', 'Phương án an ninh, trật tự và PCCC', 'Phuong_an_an_ninh_PCCC.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051813-5456d5b09371469e803872b82171c0de.docx', true, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'a21565b5-64f6-51f8-a10d-60db773c69a1', 'c0ffeeee-0001-4000-8000-000000000001', 'plan', 'Kế hoạch tổ chức sự kiện', 'Ke_hoach_to_chuc.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'a961f43d-7d6e-59cf-81cf-0ec20e69af20', 'c0ffeeee-0001-4000-8000-000000000001', 'program', 'Chương trình và nội dung thi đấu', 'Chuong_trinh_thi_dau.png', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051820-8fd2a52f7b3644f0a4ce83b1b1456496.png', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  '711e4436-fa35-540b-8991-a2ccaa436817', 'c0ffeeee-0001-4000-8000-000000000001', 'rules', 'Điều lệ giải và trọng tài', 'Dieu_le_giai_chay.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051827-feb038460f5c487fb74def0cd71fbe8f.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_documents (
  "Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc"
) VALUES (
  'aa2e828f-83bb-525d-9991-d10808aef782', 'c0ffeeee-0001-4000-8000-000000000001', 'foreign-list', 'Danh sách người nước ngoài tham dự', 'Danh_sach_nuoc_ngoai.docx', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051838-ee2ce3f938464c6fa935dd2f3b7e8e22.docx', false, TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'cac477ba-d63f-564f-9c5d-b6a5464fa341', 'd1000001-0000-4000-8000-000000000001', 'Nước khoáng thiên nhiên 500ml', 120, 'thùng', 'Thùng 24 chai phân bổ đều các trạm.', 0, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2dc2d4ee-0305-572f-a038-934e40a1894e', 'd1000001-0000-4000-8000-000000000001', 'Nước điện giải Pocari Sweat 500ml', 80, 'thùng', 'Ướp đá lạnh tại các checkpoint giữa và đích.', 1, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '5fc20aee-6422-51be-9016-17e12e998dd3', 'd1000001-0000-4000-8000-000000000001', 'Chuối tiêu chín & dưa hấu', 45, 'thùng', 'Cắt miếng tại trạm tiếp tế từ km số 5.', 2, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'dff342bc-8413-5607-9f77-a1032a90314e', 'd1000001-0000-4000-8000-000000000001', 'Gel năng lượng GU / Tailwind', 30, 'hộp', 'Phát tại trạm 10KM / 21KM / 42KM.', 3, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '65169452-a78f-5531-9bd4-0736ef264b7f', 'd1000001-0000-4000-8000-000000000001', 'Bình xịt lạnh & bộ sơ cứu y tế', 12, 'bộ', 'Trang bị cho tổ y tế & xe cơ động.', 4, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '670d1ddf-2322-5049-bed1-f5b61c7def3d', 'd2000002-0000-4000-8000-000000000002', 'Nước khoáng thiên nhiên 500ml', 120, 'thùng', 'Thùng 24 chai phân bổ đều các trạm.', 0, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'ae7709eb-b029-5a15-89b9-d7d97a9bfa08', 'd2000002-0000-4000-8000-000000000002', 'Nước điện giải Pocari Sweat 500ml', 80, 'thùng', 'Ướp đá lạnh tại các checkpoint giữa và đích.', 1, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'f8b544c7-f867-5831-a2c3-e7fa067e0e5a', 'd2000002-0000-4000-8000-000000000002', 'Chuối tiêu chín & dưa hấu', 45, 'thùng', 'Cắt miếng tại trạm tiếp tế từ km số 5.', 2, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'f7388bcf-b8ff-51a6-8533-b07cd2f7d8d1', 'd2000002-0000-4000-8000-000000000002', 'Gel năng lượng GU / Tailwind', 30, 'hộp', 'Phát tại trạm 10KM / 21KM / 42KM.', 3, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '7ba5d46d-39cd-598c-9607-5dbd9eed6de9', 'd2000002-0000-4000-8000-000000000002', 'Bình xịt lạnh & bộ sơ cứu y tế', 12, 'bộ', 'Trang bị cho tổ y tế & xe cơ động.', 4, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2d9d19e4-e830-5798-86f0-bab76a690ae9', 'd3000003-0000-4000-8000-000000000003', 'Nước khoáng thiên nhiên 500ml', 120, 'thùng', 'Thùng 24 chai phân bổ đều các trạm.', 0, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '9146e052-3719-5eb9-83a0-2fce08927886', 'd3000003-0000-4000-8000-000000000003', 'Nước điện giải Pocari Sweat 500ml', 80, 'thùng', 'Ướp đá lạnh tại các checkpoint giữa và đích.', 1, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '8b13028c-6905-5400-a7f0-668e2f60b3d6', 'd3000003-0000-4000-8000-000000000003', 'Chuối tiêu chín & dưa hấu', 45, 'thùng', 'Cắt miếng tại trạm tiếp tế từ km số 5.', 2, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '04b9b9c5-63ff-57e2-a47d-588ea18f1852', 'd3000003-0000-4000-8000-000000000003', 'Gel năng lượng GU / Tailwind', 30, 'hộp', 'Phát tại trạm 10KM / 21KM / 42KM.', 3, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '34a11468-7bef-5c9d-b4ec-86edbb27ee6b', 'd3000003-0000-4000-8000-000000000003', 'Bình xịt lạnh & bộ sơ cứu y tế', 12, 'bộ', 'Trang bị cho tổ y tế & xe cơ động.', 4, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '0d7a9548-4e2d-56d7-9571-758310dc8b11', 'd4000004-0000-4000-8000-000000000004', 'Nước khoáng thiên nhiên 500ml', 120, 'thùng', 'Thùng 24 chai phân bổ đều các trạm.', 0, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '5ba062ec-1b9c-5149-88c4-c09a0ff6dfca', 'd4000004-0000-4000-8000-000000000004', 'Nước điện giải Pocari Sweat 500ml', 80, 'thùng', 'Ướp đá lạnh tại các checkpoint giữa và đích.', 1, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '65dc9e1d-7866-5b21-91b8-2af7043fd193', 'd4000004-0000-4000-8000-000000000004', 'Chuối tiêu chín & dưa hấu', 45, 'thùng', 'Cắt miếng tại trạm tiếp tế từ km số 5.', 2, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '1129e6e8-eaca-576a-9f02-eada99d31d3f', 'd4000004-0000-4000-8000-000000000004', 'Gel năng lượng GU / Tailwind', 30, 'hộp', 'Phát tại trạm 10KM / 21KM / 42KM.', 3, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '98336309-2f32-5c3b-a2d2-aeb6840825c2', 'd4000004-0000-4000-8000-000000000004', 'Bình xịt lạnh & bộ sơ cứu y tế', 12, 'bộ', 'Trang bị cho tổ y tế & xe cơ động.', 4, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '9a1d1d0b-8e84-584c-ab1e-a5e436a20bf2', 'd5000005-0000-4000-8000-000000000005', 'Nước khoáng thiên nhiên 500ml', 120, 'thùng', 'Thùng 24 chai phân bổ đều các trạm.', 0, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '0b4f4e81-5bc9-5643-b73b-08d18c5cb855', 'd5000005-0000-4000-8000-000000000005', 'Nước điện giải Pocari Sweat 500ml', 80, 'thùng', 'Ướp đá lạnh tại các checkpoint giữa và đích.', 1, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '542706d7-3735-5811-90f0-4e64c81babb6', 'd5000005-0000-4000-8000-000000000005', 'Chuối tiêu chín & dưa hấu', 45, 'thùng', 'Cắt miếng tại trạm tiếp tế từ km số 5.', 2, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'c214c18d-7088-5e89-97cf-779dfacb246b', 'd5000005-0000-4000-8000-000000000005', 'Gel năng lượng GU / Tailwind', 30, 'hộp', 'Phát tại trạm 10KM / 21KM / 42KM.', 3, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_supplies (
  "Id","EventId","Name","Quantity","Unit","Notes","SortOrder","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '63b496a5-18a9-53d6-91ff-60af6e8186f6', 'd5000005-0000-4000-8000-000000000005', 'Bình xịt lạnh & bộ sơ cứu y tế', 12, 'bộ', 'Trang bị cho tổ y tế & xe cơ động.', 4, TIMESTAMPTZ '2026-11-01T00:00:00+00', TIMESTAMPTZ '2026-11-01T00:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;

-- 7A. Event 1 (Today 2026-12-09) Registrations & Payments (33 Paid = 40,300,000 VND)
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'e33b830b-bedd-5403-8cef-85ed8bfa325b', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Confirmed', 'NotStarted',
  'Nguyễn Văn An', 'an.nguyen@raceday.vn', '0902000002', DATE '1998-05-20', 'Male', '079490076',
  170, 62, 'O', 'Người thân An', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50001',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '7981e07e-73f2-5d6c-857a-4a44a4f913a9', 'e33b830b-bedd-5403-8cef-85ed8bfa325b', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000101', 880100000000101, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '8e0b399d-190f-576f-9ee8-a03ce321e82f', '7981e07e-73f2-5d6c-857a-4a44a4f913a9', 'pay-880100000000101', 'payos_tx_880100000000101', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000101","orderCode":880100000000101,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '1afbd7a4-5863-5a7e-bdc7-2d8b5dc4164d', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 'Confirmed', 'NotStarted',
  'Trần Văn Bình', 'binh.tran@raceday.vn', '0903000003', DATE '1999-08-12', 'Male', '079490077',
  170, 62, 'O', 'Người thân Bình', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50002',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'fc4817d8-b4b6-52a2-a01f-2176cefe0626', '1afbd7a4-5863-5a7e-bdc7-2d8b5dc4164d', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000102', 880100000000102, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'aa86a670-f422-5035-9e46-76cbf3301a2f', 'fc4817d8-b4b6-52a2-a01f-2176cefe0626', 'pay-880100000000102', 'payos_tx_880100000000102', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000102","orderCode":880100000000102,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '0eaf2ec6-e1fb-5def-a58a-1be607a3ea4d', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'Confirmed', 'NotStarted',
  'Phạm Minh Dũng', 'dung.pham@raceday.vn', '0905000005', DATE '2000-11-25', 'Male', '079490078',
  170, 62, 'O', 'Người thân Dũng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50003',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '75cdd0a5-e51f-578c-9d9b-245f08708b5e', '0eaf2ec6-e1fb-5def-a58a-1be607a3ea4d', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000103', 880100000000103, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'd7252acb-1c3e-5cac-bbe8-2db3f8125208', '75cdd0a5-e51f-578c-9d9b-245f08708b5e', 'pay-880100000000103', 'payos_tx_880100000000103', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000103","orderCode":880100000000103,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'b7e98f2b-cbb1-525f-8938-620977b36afc', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0001-4000-8000-000000000001', 'Confirmed', 'NotStarted',
  'Lê Thị Hoa', 'hoa.le@raceday.vn', '0906000006', DATE '1997-03-08', 'Female', '079490079',
  170, 62, 'O', 'Người thân Hoa', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50004',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2b9af366-be1b-533e-886d-a4e696a97725', 'b7e98f2b-cbb1-525f-8938-620977b36afc', 'f1111111-0001-4000-8000-000000000001', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000104', 880100000000104, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '66191fe8-a1e8-556a-9d6c-6a7e9c8c5387', '2b9af366-be1b-533e-886d-a4e696a97725', 'pay-880100000000104', 'payos_tx_880100000000104', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000104","orderCode":880100000000104,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '911c167a-1749-589d-8e89-759e680228e2', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0002-4000-8000-000000000002', 'Confirmed', 'NotStarted',
  'Võ Quốc Khánh', 'khanh.vo@raceday.vn', '0907000007', DATE '1996-07-19', 'Male', '079490080',
  170, 62, 'O', 'Người thân Khánh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50005',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'c58da56a-b33e-54ac-8ff6-141aafcca8d8', '911c167a-1749-589d-8e89-759e680228e2', 'f1111111-0002-4000-8000-000000000002', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000105', 880100000000105, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '718988a8-a940-592e-bd20-3d421aaf4b02', 'c58da56a-b33e-54ac-8ff6-141aafcca8d8', 'pay-880100000000105', 'payos_tx_880100000000105', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000105","orderCode":880100000000105,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '137b8963-9746-5243-8511-a7095c107988', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0003-4000-8000-000000000003', 'Confirmed', 'NotStarted',
  'Phạm Ngọc Lan', 'lan.pham@raceday.vn', '0908000008', DATE '2001-01-14', 'Female', '079490081',
  170, 62, 'O', 'Người thân Lan', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50006',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'f48da42a-fffb-53ea-9f20-cc1bf5c256bf', '137b8963-9746-5243-8511-a7095c107988', 'f1111111-0003-4000-8000-000000000003', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000106', 880100000000106, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'fd4d66dc-0e07-54a9-9b6d-f2ec80493a5e', 'f48da42a-fffb-53ea-9f20-cc1bf5c256bf', 'pay-880100000000106', 'payos_tx_880100000000106', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000106","orderCode":880100000000106,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'b5fcba60-41fd-58ef-883e-4d9d78086085', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0004-4000-8000-000000000004', 'Confirmed', 'NotStarted',
  'Đỗ Hoàng Minh', 'minh.do@raceday.vn', '0909000009', DATE '1995-09-30', 'Male', '079490082',
  170, 62, 'O', 'Người thân Minh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50007',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '38955547-c423-51c2-8f8c-4360975a3249', 'b5fcba60-41fd-58ef-883e-4d9d78086085', 'f1111111-0004-4000-8000-000000000004', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000107', 880100000000107, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '29d40043-8961-5ebe-aad5-e6a0f4e530a6', '38955547-c423-51c2-8f8c-4360975a3249', 'pay-880100000000107', 'payos_tx_880100000000107', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000107","orderCode":880100000000107,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'cd9c95bb-dc35-5a94-bd37-ec67b4013f91', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0005-4000-8000-000000000005', 'Confirmed', 'NotStarted',
  'Bùi Thanh Nga', 'nga.bui@raceday.vn', '0910000010', DATE '1998-12-02', 'Female', '079490083',
  170, 62, 'O', 'Người thân Nga', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50008',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2296c9e7-a48b-52c5-87df-e887707236db', 'cd9c95bb-dc35-5a94-bd37-ec67b4013f91', 'f1111111-0005-4000-8000-000000000005', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000108', 880100000000108, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'b0210703-bff5-54b3-818d-1ed1438cae7a', '2296c9e7-a48b-52c5-87df-e887707236db', 'pay-880100000000108', 'payos_tx_880100000000108', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000108","orderCode":880100000000108,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '52197802-43bf-578c-9027-cd06fe34848c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0006-4000-8000-000000000006', 'Confirmed', 'NotStarted',
  'Hoàng Văn Phúc', 'phuc.hoang@raceday.vn', '0911000011', DATE '1994-04-22', 'Male', '079490084',
  170, 62, 'O', 'Người thân Phúc', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50009',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '8460058b-9b5b-5971-80a7-a2ceaed733e3', '52197802-43bf-578c-9027-cd06fe34848c', 'f1111111-0006-4000-8000-000000000006', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000109', 880100000000109, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '95f4d96e-23cd-5f04-b711-42505cc222b7', '8460058b-9b5b-5971-80a7-a2ceaed733e3', 'pay-880100000000109', 'payos_tx_880100000000109', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000109","orderCode":880100000000109,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'acaae98d-7fc2-5eba-972b-181bc7969a05', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0007-4000-8000-000000000007', 'Confirmed', 'NotStarted',
  'Đào Mỹ Quỳnh', 'quynh.dao@raceday.vn', '0912000012', DATE '1999-06-11', 'Female', '079490085',
  170, 62, 'O', 'Người thân Quỳnh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-20T04:00:00+00', NULL, '50010',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:00:00+00', 900000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-09T01:15:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-09T01:16:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'e04f70fb-9be0-5dd6-85e8-36859c7f1668', 'acaae98d-7fc2-5eba-972b-181bc7969a05', 'f1111111-0007-4000-8000-000000000007', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000110', 880100000000110, NULL, TIMESTAMPTZ '2026-11-20T04:02:00+00',
  TIMESTAMPTZ '2026-11-20T04:00:00+00', TIMESTAMPTZ '2026-11-20T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '298c8c68-6e49-59ed-93e8-b7b34d4ec9b5', 'e04f70fb-9be0-5dd6-85e8-36859c7f1668', 'pay-880100000000110', 'payos_tx_880100000000110', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000110","orderCode":880100000000110,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-20T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-20T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'd232d8bc-3801-5cc5-ba68-6ddc5575651d', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'f1111111-0008-4000-8000-000000000008', 'PendingApproval', 'NotStarted',
  'Ngô Đức Sơn', 'son.ngo@raceday.vn', '0913000013', DATE '1993-10-05', 'Male', '079490086',
  170, 62, 'O', 'Người thân Sơn', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$["asthma"]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-28T04:00:00+00', NULL, '50011',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', TIMESTAMPTZ '2026-11-28T04:00:00+00', 900000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '4b5e41ca-44b4-56e9-bac2-5dd4866b6c9e', 'd232d8bc-3801-5cc5-ba68-6ddc5575651d', 'f1111111-0008-4000-8000-000000000008', 900000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000111', 880100000000111, NULL, TIMESTAMPTZ '2026-11-28T04:02:00+00',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'Registration', NULL, 0.00, 900000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '094bd248-5fd8-5fb3-bcb7-eccff8bc1c2f', '4b5e41ca-44b4-56e9-bac2-5dd4866b6c9e', 'pay-880100000000111', 'payos_tx_880100000000111', 'charge', 'Succeeded', 900000.00, $j${"code":"00","data":{"id":"payos_880100000000111","orderCode":880100000000111,"amount":900000,"amountPaid":900000,"status":"PAID","createdAt":"2026-11-28T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-28T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '2d403d26-929f-5920-bb0b-2115d16e9257', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0009-4000-8000-000000000009', 'Finished', 'Finished',
  'Lý Bảo Trâm', 'tram.ly@raceday.vn', '0914000014', DATE '2002-02-28', 'Female', '079490087',
  170, 62, 'O', 'Người thân Trâm', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100401',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:46:20+00', 2780
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '48c95912-e93a-589f-9aee-899eeeac0366', '2d403d26-929f-5920-bb0b-2115d16e9257', 'f1111111-0009-4000-8000-000000000009', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000112', 880100000000112, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '023ca029-7d1f-56b6-b72f-df3bb6504384', '48c95912-e93a-589f-9aee-899eeeac0366', 'pay-880100000000112', 'payos_tx_880100000000112', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000112","orderCode":880100000000112,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '1dd28a97-767a-5146-a9bc-1303ee977d85', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0010-4000-8000-000000000010', 'Finished', 'Finished',
  'Mai Khánh Uyên', 'uyen.mai@raceday.vn', '0915000015', DATE '2000-08-16', 'Female', '079490088',
  170, 62, 'O', 'Người thân Uyên', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100402',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:48:20+00', 2925
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '18d8b908-1c17-5f2e-8a58-f1821ca76c1b', '1dd28a97-767a-5146-a9bc-1303ee977d85', 'f1111111-0010-4000-8000-000000000010', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000113', 880100000000113, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'd81e07c4-fb2e-5c93-aa82-d785221a0457', '18d8b908-1c17-5f2e-8a58-f1821ca76c1b', 'pay-880100000000113', 'payos_tx_880100000000113', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000113","orderCode":880100000000113,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'dc928ffa-5251-561d-b7f1-050dac5bb095', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0014-4000-8000-000000000014', 'Finished', 'Finished',
  'Vũ Gia Bảo', 'runner14@raceday.vn', '0916000014', DATE '1992-03-15', 'Male', '079490089',
  170, 62, 'O', 'Người thân Bảo', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100403',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:50:20+00', 3070
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd2091bc7-dac0-5ca1-906c-d809eac65d3b', 'dc928ffa-5251-561d-b7f1-050dac5bb095', 'f1111111-0014-4000-8000-000000000014', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000114', 880100000000114, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'fb2d0928-d04b-5bdd-8e7c-4dc82a38e335', 'd2091bc7-dac0-5ca1-906c-d809eac65d3b', 'pay-880100000000114', 'payos_tx_880100000000114', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000114","orderCode":880100000000114,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '6c24d824-f553-57b9-8751-a2d091f4e9d8', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0015-4000-8000-000000000015', 'Confirmed', 'Running',
  'Nguyễn Thảo Vy', 'runner15@raceday.vn', '0916000015', DATE '1993-04-16', 'Female', '079490090',
  170, 62, 'O', 'Người thân Vy', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100404',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'e9aa04a2-d7be-5a00-ac33-af3a26a143ec', '6c24d824-f553-57b9-8751-a2d091f4e9d8', 'f1111111-0015-4000-8000-000000000015', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000115', 880100000000115, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '435d2e86-eede-519c-afc9-80a67c1d2954', 'e9aa04a2-d7be-5a00-ac33-af3a26a143ec', 'pay-880100000000115', 'payos_tx_880100000000115', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000115","orderCode":880100000000115,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'ff479255-1b62-5718-8e9e-4c955e840e4c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0016-4000-8000-000000000016', 'Confirmed', 'Running',
  'Trần Quốc Trung', 'runner16@raceday.vn', '0916000016', DATE '1994-05-17', 'Male', '079490091',
  170, 62, 'O', 'Người thân Trung', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100405',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '6344f1fe-56b1-5de0-8857-2c868e6889d7', 'ff479255-1b62-5718-8e9e-4c955e840e4c', 'f1111111-0016-4000-8000-000000000016', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000116', 880100000000116, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'df5f5818-eb6c-5003-98de-1c97c598b9fd', '6344f1fe-56b1-5de0-8857-2c868e6889d7', 'pay-880100000000116', 'payos_tx_880100000000116', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000116","orderCode":880100000000116,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '1a9feb79-3c8e-5431-a684-3a7f6766b7dd', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0017-4000-8000-000000000017', 'Confirmed', 'Running',
  'Lê Minh Thư', 'runner17@raceday.vn', '0916000017', DATE '1995-06-18', 'Female', '079490092',
  170, 62, 'O', 'Người thân Thư', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100406',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '0442719a-0ce1-5f26-af82-f57a57f047bb', '1a9feb79-3c8e-5431-a684-3a7f6766b7dd', 'f1111111-0017-4000-8000-000000000017', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000117', 880100000000117, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'b4cb12c3-b110-5b95-a4a3-0bfd6a07e9f7', '0442719a-0ce1-5f26-af82-f57a57f047bb', 'pay-880100000000117', 'payos_tx_880100000000117', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000117","orderCode":880100000000117,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'acbffc9a-cc5e-5c90-a818-afbe3a5351a0', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0018-4000-8000-000000000018', 'Confirmed', 'Running',
  'Phạm Tuấn Kiệt', 'runner18@raceday.vn', '0916000018', DATE '1996-07-19', 'Male', '079490093',
  170, 62, 'O', 'Người thân Kiệt', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100407',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2ce886dc-e5c9-5651-8d26-6726000651c8', 'acbffc9a-cc5e-5c90-a818-afbe3a5351a0', 'f1111111-0018-4000-8000-000000000018', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000118', 880100000000118, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '694f5e51-2d75-5458-a78c-ae6b9ddd26b5', '2ce886dc-e5c9-5651-8d26-6726000651c8', 'pay-880100000000118', 'payos_tx_880100000000118', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000118","orderCode":880100000000118,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '404684be-523c-5b21-bb08-707f8e31097a', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0019-4000-8000-000000000019', 'Confirmed', 'Running',
  'Hoàng Diệu Linh', 'runner19@raceday.vn', '0916000019', DATE '1997-08-20', 'Female', '079490094',
  170, 62, 'O', 'Người thân Linh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100408',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '4c6b7d65-1ba7-5183-a54d-42f59a58cee1', '404684be-523c-5b21-bb08-707f8e31097a', 'f1111111-0019-4000-8000-000000000019', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000119', 880100000000119, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'a6a1b7de-5d30-5f33-95b1-e8f67f6a461b', '4c6b7d65-1ba7-5183-a54d-42f59a58cee1', 'pay-880100000000119', 'payos_tx_880100000000119', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000119","orderCode":880100000000119,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'effe6ed6-e51e-56fa-902a-780857dc28cc', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0020-4000-8000-000000000020', 'Confirmed', 'Running',
  'Đặng Nhật Nam', 'runner20@raceday.vn', '0916000020', DATE '1998-09-21', 'Male', '079490095',
  170, 62, 'O', 'Người thân Nam', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100409',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '5efffa06-b72d-5d26-a00c-4abdc96df1c0', 'effe6ed6-e51e-56fa-902a-780857dc28cc', 'f1111111-0020-4000-8000-000000000020', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000120', 880100000000120, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '5582bc79-a665-5856-b050-c3d483539f00', '5efffa06-b72d-5d26-a00c-4abdc96df1c0', 'pay-880100000000120', 'payos_tx_880100000000120', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000120","orderCode":880100000000120,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '62c99cac-6797-511c-bd2d-10f018887b70', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0021-4000-8000-000000000021', 'Confirmed', 'Running',
  'Bùi Phương Anh', 'runner21@raceday.vn', '0916000021', DATE '1999-10-22', 'Female', '079490096',
  170, 62, 'O', 'Người thân Anh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100410',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '02f618c5-ce34-5ba1-88b9-3cf44252811a', '62c99cac-6797-511c-bd2d-10f018887b70', 'f1111111-0021-4000-8000-000000000021', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000121', 880100000000121, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '413dc88a-5a36-536a-beaa-5d0a80bfac16', '02f618c5-ce34-5ba1-88b9-3cf44252811a', 'pay-880100000000121', 'payos_tx_880100000000121', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000121","orderCode":880100000000121,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '9b4a64cb-b393-5d64-9331-b899d5283f67', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0022-4000-8000-000000000022', 'Confirmed', 'Running',
  'Ngô Hải Đăng', 'runner22@raceday.vn', '0916000022', DATE '2000-11-23', 'Male', '079490097',
  170, 62, 'O', 'Người thân Đăng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100411',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd5590a8e-31b0-5fde-be54-7190a522e984', '9b4a64cb-b393-5d64-9331-b899d5283f67', 'f1111111-0022-4000-8000-000000000022', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000122', 880100000000122, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '7cae851d-75c8-5cd8-b5ce-0d229526819a', 'd5590a8e-31b0-5fde-be54-7190a522e984', 'pay-880100000000122', 'payos_tx_880100000000122', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000122","orderCode":880100000000122,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '3b4ce597-88a8-5a89-a9ae-79fd04627f52', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'f1111111-0023-4000-8000-000000000023', 'Confirmed', 'Running',
  'Đỗ Thu Trang', 'runner23@raceday.vn', '0916000023', DATE '2001-12-24', 'Female', '079490098',
  170, 62, 'O', 'Người thân Trang', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-18T03:00:00+00', NULL, '100412',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:00:00+00', 1200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T08:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T08:32:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'f258d5ac-5ef5-5a87-b913-caf0e6426b98', '3b4ce597-88a8-5a89-a9ae-79fd04627f52', 'f1111111-0023-4000-8000-000000000023', 1200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000123', 880100000000123, NULL, TIMESTAMPTZ '2026-11-18T03:03:00+00',
  TIMESTAMPTZ '2026-11-18T03:00:00+00', TIMESTAMPTZ '2026-11-18T03:03:00+00', 'Registration', NULL, 0.00, 1200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'ba9dc380-8024-5260-9429-a5079ade83c8', 'f258d5ac-5ef5-5a87-b913-caf0e6426b98', 'pay-880100000000123', 'payos_tx_880100000000123', 'charge', 'Succeeded', 1200000.00, $j${"code":"00","data":{"id":"payos_880100000000123","orderCode":880100000000123,"amount":1200000,"amountPaid":1200000,"status":"PAID","createdAt":"2026-11-18T03:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-18T03:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'acfdb2a1-2f2d-5100-a6f8-1e1e4ba63150', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0024-4000-8000-000000000024', 'Finished', 'Finished',
  'Huỳnh Trọng Nghĩa', 'runner24@raceday.vn', '0916000024', DATE '1990-01-25', 'Male', '079490099',
  170, 62, 'O', 'Người thân Nghĩa', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210901',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T23:26:50+00', 5210
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '03ee40d3-4475-595a-9ee6-ef6f1dc18c0a', 'acfdb2a1-2f2d-5100-a6f8-1e1e4ba63150', 'f1111111-0024-4000-8000-000000000024', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000124', 880100000000124, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '0ff6731c-c819-515b-a186-b9b172e4f42e', '03ee40d3-4475-595a-9ee6-ef6f1dc18c0a', 'pay-880100000000124', 'payos_tx_880100000000124', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000124","orderCode":880100000000124,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '9a9b20a4-65fc-5ded-aeb5-ce2468dbab6c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0025-4000-8000-000000000025', 'Finished', 'Finished',
  'Võ Kim Ngân', 'runner25@raceday.vn', '0916000025', DATE '1991-02-01', 'Female', '079490100',
  170, 62, 'O', 'Người thân Ngân', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210902',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T23:29:50+00', 5420
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '887de595-7360-529c-b256-3c4e6dd01176', '9a9b20a4-65fc-5ded-aeb5-ce2468dbab6c', 'f1111111-0025-4000-8000-000000000025', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000125', 880100000000125, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '4668db03-2c07-5dcc-b39f-908dd55e9cc5', '887de595-7360-529c-b256-3c4e6dd01176', 'pay-880100000000125', 'payos_tx_880100000000125', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000125","orderCode":880100000000125,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'c5790024-2bad-5dcb-8ef7-a613bc523a4e', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0026-4000-8000-000000000026', 'Confirmed', 'Running',
  'Phan Thành Đạt', 'runner26@raceday.vn', '0916000026', DATE '1992-03-02', 'Male', '079490101',
  170, 62, 'O', 'Người thân Đạt', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210903',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '42618e65-fd30-5c39-a6fc-82a5bed47e33', 'c5790024-2bad-5dcb-8ef7-a613bc523a4e', 'f1111111-0026-4000-8000-000000000026', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000126', 880100000000126, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '2cc7b0a4-115b-54b9-bb2e-34f4c4a16ce2', '42618e65-fd30-5c39-a6fc-82a5bed47e33', 'pay-880100000000126', 'payos_tx_880100000000126', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000126","orderCode":880100000000126,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '86d134d4-d5f8-53ad-a765-5619ba7931b6', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0027-4000-8000-000000000027', 'Confirmed', 'Running',
  'Trịnh Ngọc Ánh', 'runner27@raceday.vn', '0916000027', DATE '1993-04-03', 'Female', '079490102',
  170, 62, 'O', 'Người thân Ánh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210904',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '4bcbcdd8-65c0-5e5c-b0fc-a1416b1fdea7', '86d134d4-d5f8-53ad-a765-5619ba7931b6', 'f1111111-0027-4000-8000-000000000027', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000127', 880100000000127, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'e01d75f8-babc-5429-90da-db44200068f1', '4bcbcdd8-65c0-5e5c-b0fc-a1416b1fdea7', 'pay-880100000000127', 'payos_tx_880100000000127', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000127","orderCode":880100000000127,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'e30fd4ec-3595-55cd-8c32-f6b3899c7187', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0028-4000-8000-000000000028', 'Confirmed', 'Running',
  'Lý Công Hậu', 'runner28@raceday.vn', '0916000028', DATE '1994-05-04', 'Male', '079490103',
  170, 62, 'O', 'Người thân Hậu', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210905',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '7d83d93a-01c1-50f3-a489-b903d756959b', 'e30fd4ec-3595-55cd-8c32-f6b3899c7187', 'f1111111-0028-4000-8000-000000000028', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000128', 880100000000128, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'ade6fdc7-53d4-5ba6-bdc5-391075641475', '7d83d93a-01c1-50f3-a489-b903d756959b', 'pay-880100000000128', 'payos_tx_880100000000128', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000128","orderCode":880100000000128,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '4fcab854-8862-54ee-a28b-c051831a3bad', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0029-4000-8000-000000000029', 'Confirmed', 'Running',
  'Dương Tường Vi', 'runner29@raceday.vn', '0916000029', DATE '1995-06-05', 'Female', '079490104',
  170, 62, 'O', 'Người thân Vi', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210906',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '3116a76f-f302-5499-a1ec-1b73338b6a65', '4fcab854-8862-54ee-a28b-c051831a3bad', 'f1111111-0029-4000-8000-000000000029', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000129', 880100000000129, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '66636094-bf6b-5cbf-86a8-a3a3465dbc66', '3116a76f-f302-5499-a1ec-1b73338b6a65', 'pay-880100000000129', 'payos_tx_880100000000129', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000129","orderCode":880100000000129,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'dfde955a-b1eb-5081-9cdc-c594f378aaaa', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0030-4000-8000-000000000030', 'Confirmed', 'Running',
  'Tạ Quang Khải', 'runner30@raceday.vn', '0916000030', DATE '1996-07-06', 'Male', '079490105',
  170, 62, 'O', 'Người thân Khải', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210907',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd367a749-f2ea-5737-a49b-1e3dc21f9788', 'dfde955a-b1eb-5081-9cdc-c594f378aaaa', 'f1111111-0030-4000-8000-000000000030', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000130', 880100000000130, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'e9597b22-27ad-5ccd-a6dc-1c1946cd0c9c', 'd367a749-f2ea-5737-a49b-1e3dc21f9788', 'pay-880100000000130', 'payos_tx_880100000000130', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000130","orderCode":880100000000130,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '6ea5c0a2-9193-5e95-9e4a-c78335e77bd6', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0031-4000-8000-000000000031', 'Confirmed', 'Running',
  'Nguyễn Hà My', 'runner31@raceday.vn', '0916000031', DATE '1997-08-07', 'Female', '079490106',
  170, 62, 'O', 'Người thân My', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210908',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd874dbb5-3de7-5e3d-ab35-12797fca8ebc', '6ea5c0a2-9193-5e95-9e4a-c78335e77bd6', 'f1111111-0031-4000-8000-000000000031', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000131', 880100000000131, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '0d0bd5a2-70e7-5bc0-8ac6-56d0440e149e', 'd874dbb5-3de7-5e3d-ab35-12797fca8ebc', 'pay-880100000000131', 'payos_tx_880100000000131', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000131","orderCode":880100000000131,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '7d3b30c4-1e39-502f-b108-6871a068110c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0032-4000-8000-000000000032', 'Confirmed', 'Running',
  'Lương Tiến Dũng', 'runner32@raceday.vn', '0916000032', DATE '1998-09-08', 'Male', '079490107',
  170, 62, 'O', 'Người thân Dũng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210909',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '11a4332d-3f99-55f8-be36-a46312bba59e', '7d3b30c4-1e39-502f-b108-6871a068110c', 'f1111111-0032-4000-8000-000000000032', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000132', 880100000000132, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '58a7cb74-bdea-5534-a6c0-99901c91bc97', '11a4332d-3f99-55f8-be36-a46312bba59e', 'pay-880100000000132', 'payos_tx_880100000000132', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000132","orderCode":880100000000132,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '4c3ba256-a6de-5176-89de-c4a4f299ccbc', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'f1111111-0033-4000-8000-000000000033', 'Confirmed', 'Running',
  'Mai Hồng Nhung', 'runner33@raceday.vn', '0916000033', DATE '1999-10-09', 'Female', '079490108',
  170, 62, 'O', 'Người thân Nhung', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-11-15T03:00:00+00', NULL, '210910',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-12-08T07:30:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-12-08T07:35:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '1c6647f3-55b6-5d0b-afeb-63f8a03c0c27', '4c3ba256-a6de-5176-89de-c4a4f299ccbc', 'f1111111-0033-4000-8000-000000000033', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880100000000133', 880100000000133, NULL, TIMESTAMPTZ '2026-11-15T03:04:00+00',
  TIMESTAMPTZ '2026-11-15T03:00:00+00', TIMESTAMPTZ '2026-11-15T03:04:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '54bdd5e9-6a2e-5346-a777-982f28daa06a', '1c6647f3-55b6-5d0b-afeb-63f8a03c0c27', 'pay-880100000000133', 'payos_tx_880100000000133', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880100000000133","orderCode":880100000000133,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-11-15T03:04:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-11-15T03:04:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO finance.event_ledgers (
  "Id","EventId","OrganizerUserId","EventName","Currency",
  "TicketsSold","GrossRevenue","RefundedTotal","WithdrawnTotal","PayoutPending","RefundPending","UpdatedAtUtc"
) VALUES (
  '0b3a5adb-d0c1-514d-86d4-9c7c23188f4f', 'd1000001-0000-4000-8000-000000000001', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Sài Gòn Riverside Marathon 2026', 'VND',
  33, 40300000.00, 0.00, 0.00, 10000000.00, 0.00, TIMESTAMPTZ '2026-12-09T01:30:00+00'
) ON CONFLICT ("EventId") DO UPDATE SET
  "TicketsSold" = EXCLUDED."TicketsSold",
  "GrossRevenue" = EXCLUDED."GrossRevenue",
  "RefundedTotal" = EXCLUDED."RefundedTotal",
  "WithdrawnTotal" = EXCLUDED."WithdrawnTotal",
  "PayoutPending" = EXCLUDED."PayoutPending",
  "RefundPending" = EXCLUDED."RefundPending",
  "UpdatedAtUtc" = NOW();

INSERT INTO finance.payout_requests (
  "Id","EventId","OrganizerUserId","EventName","Amount","Note","Status",
  "BankName","AccountNumber","AccountHolderName","Branch","TransferNote","Bin",
  "CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'b31db085-01fd-5f7e-b6f8-3a6a747e1423', 'd1000001-0000-4000-8000-000000000001', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Sài Gòn Riverside Marathon 2026',
  10000000.00, 'Tạm ứng chi phí trạm tiếp tế và nhân sự ngày đua 09/12', 'Pending',
  'MBBank', '0941239461', 'TRAN HUY HOANG', 'Chi nhánh TP.HCM', 'Giai ngan Sai Gon Riverside dot 1', '970422',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:30:00+00'
) ON CONFLICT ("Id") DO NOTHING;

-- 7B. Event 2 (Completed 2026-11-29) Registrations & Payments (35 Paid + 1 Refunded = 48,900,000 Gross)
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Finished', 'Finished',
  'Nguyễn Văn An', 'an.nguyen@raceday.vn', '0902000002', DATE '1998-05-20', 'Male', '079701287',
  170, 62, 'O', 'Người thân An', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50001',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:52:15+00', 1320
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'f9226c8b-459d-5144-9d17-e7f29b3e9c43', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000201', 880200000000201, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'b728f838-4ed1-5188-a64b-5256c4dd194c', 'f9226c8b-459d-5144-9d17-e7f29b3e9c43', 'pay-880200000000201', 'payos_tx_880200000000201', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000201","orderCode":880200000000201,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 'Finished', 'Finished',
  'Trần Văn Bình', 'binh.tran@raceday.vn', '0903000003', DATE '1999-08-12', 'Male', '079701288',
  170, 62, 'O', 'Người thân Bình', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50002',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:53:15+00', 1395
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '89310c33-ac41-5ecb-a13d-94093edba16b', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000202', 880200000000202, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'c472908f-f304-553f-a16a-d9663735cfa6', '89310c33-ac41-5ecb-a13d-94093edba16b', 'pay-880200000000202', 'payos_tx_880200000000202', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000202","orderCode":880200000000202,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'Finished', 'Finished',
  'Phạm Minh Dũng', 'dung.pham@raceday.vn', '0905000005', DATE '2000-11-25', 'Male', '079701289',
  170, 62, 'O', 'Người thân Dũng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50003',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:54:15+00', 1470
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '11829215-a998-5f11-a9be-1f917aa85dfd', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000203', 880200000000203, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'd6d22e8a-46b2-5bf5-b450-9d658ce02017', '11829215-a998-5f11-a9be-1f917aa85dfd', 'pay-880200000000203', 'payos_tx_880200000000203', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000203","orderCode":880200000000203,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'efa30cde-3420-5f61-aed9-7f73bafede9f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f1111111-0001-4000-8000-000000000001', 'Finished', 'Finished',
  'Lê Thị Hoa', 'hoa.le@raceday.vn', '0906000006', DATE '1997-03-08', 'Female', '079701290',
  170, 62, 'O', 'Người thân Hoa', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50004',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:55:15+00', 1545
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '9b697a3f-d556-5f83-aa78-4b8a2cea2635', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'f1111111-0001-4000-8000-000000000001', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000204', 880200000000204, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'c19f3052-2669-5cf6-b453-6b1f1d475ba6', '9b697a3f-d556-5f83-aa78-4b8a2cea2635', 'pay-880200000000204', 'payos_tx_880200000000204', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000204","orderCode":880200000000204,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '11b25965-e2f1-555f-9264-86497eca39a5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f1111111-0002-4000-8000-000000000002', 'Finished', 'Finished',
  'Võ Quốc Khánh', 'khanh.vo@raceday.vn', '0907000007', DATE '1996-07-19', 'Male', '079701291',
  170, 62, 'O', 'Người thân Khánh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50005',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:56:15+00', 1620
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '26aba333-4857-5f6d-9297-dd7b701deb1e', '11b25965-e2f1-555f-9264-86497eca39a5', 'f1111111-0002-4000-8000-000000000002', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000205', 880200000000205, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '2a97d2c4-2681-539b-bcc7-a2978803985e', '26aba333-4857-5f6d-9297-dd7b701deb1e', 'pay-880200000000205', 'payos_tx_880200000000205', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000205","orderCode":880200000000205,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f1111111-0003-4000-8000-000000000003', 'Finished', 'Finished',
  'Phạm Ngọc Lan', 'lan.pham@raceday.vn', '0908000008', DATE '2001-01-14', 'Female', '079701292',
  170, 62, 'O', 'Người thân Lan', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50006',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:57:15+00', 1695
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2247cb97-5059-59a2-9d60-2de115336508', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'f1111111-0003-4000-8000-000000000003', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000206', 880200000000206, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '393d3797-8f46-599f-8114-11491d77905b', '2247cb97-5059-59a2-9d60-2de115336508', 'pay-880200000000206', 'payos_tx_880200000000206', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000206","orderCode":880200000000206,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f1111111-0004-4000-8000-000000000004', 'Finished', 'Finished',
  'Đỗ Hoàng Minh', 'minh.do@raceday.vn', '0909000009', DATE '1995-09-30', 'Male', '079701293',
  170, 62, 'O', 'Người thân Minh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50007',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:58:15+00', 1770
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd74a425c-ddf6-58a2-956b-805b7f35df48', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'f1111111-0004-4000-8000-000000000004', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000207', 880200000000207, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '1fc46c1a-b94d-5f6e-bbe4-a256b0393b4d', 'd74a425c-ddf6-58a2-956b-805b7f35df48', 'pay-880200000000207', 'payos_tx_880200000000207', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000207","orderCode":880200000000207,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f1111111-0005-4000-8000-000000000005', 'Finished', 'Finished',
  'Bùi Thanh Nga', 'nga.bui@raceday.vn', '0910000010', DATE '1998-12-02', 'Female', '079701294',
  170, 62, 'O', 'Người thân Nga', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-10T04:00:00+00', NULL, '50008',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:00:00+00', 600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:59:15+00', 1845
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '47d39f22-03a8-557f-89ba-cb6a484cf510', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'f1111111-0005-4000-8000-000000000005', 600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000208', 880200000000208, NULL, TIMESTAMPTZ '2026-10-10T04:02:00+00',
  TIMESTAMPTZ '2026-10-10T04:00:00+00', TIMESTAMPTZ '2026-10-10T04:02:00+00', 'Registration', NULL, 0.00, 600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '8c481a0f-4075-5bb7-a175-aaecc1ab29a8', '47d39f22-03a8-557f-89ba-cb6a484cf510', 'pay-880200000000208', 'payos_tx_880200000000208', 'charge', 'Succeeded', 600000.00, $j${"code":"00","data":{"id":"payos_880200000000208","orderCode":880200000000208,"amount":600000,"amountPaid":600000,"status":"PAID","createdAt":"2026-10-10T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-10T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0006-4000-8000-000000000006', 'Finished', 'Finished',
  'Hoàng Văn Phúc', 'phuc.hoang@raceday.vn', '0911000011', DATE '1994-04-22', 'Male', '079701295',
  170, 62, 'O', 'Người thân Phúc', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100401',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:43:10+00', 2580
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2090b5f9-b1df-571c-b405-6c5a0ae31fa9', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'f1111111-0006-4000-8000-000000000006', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000209', 880200000000209, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'dbd21092-95c7-52af-b153-82177bd2d3d6', '2090b5f9-b1df-571c-b405-6c5a0ae31fa9', 'pay-880200000000209', 'payos_tx_880200000000209', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000209","orderCode":880200000000209,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0007-4000-8000-000000000007', 'Finished', 'Finished',
  'Đào Mỹ Quỳnh', 'quynh.dao@raceday.vn', '0912000012', DATE '1999-06-11', 'Female', '079701296',
  170, 62, 'O', 'Người thân Quỳnh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100402',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:45:10+00', 2690
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '328faba7-027c-509b-a7d0-e74230a13d45', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'f1111111-0007-4000-8000-000000000007', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000210', 880200000000210, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '2f8ec026-fc33-5d39-b569-3580ea8b4ca3', '328faba7-027c-509b-a7d0-e74230a13d45', 'pay-880200000000210', 'payos_tx_880200000000210', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000210","orderCode":880200000000210,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0008-4000-8000-000000000008', 'Finished', 'Finished',
  'Ngô Đức Sơn', 'son.ngo@raceday.vn', '0913000013', DATE '1993-10-05', 'Male', '079701297',
  170, 62, 'O', 'Người thân Sơn', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100403',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:47:10+00', 2800
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '036972e5-f97b-591b-95bd-eb10290c8f70', 'f230ff01-4d78-5913-9735-5e4404462df7', 'f1111111-0008-4000-8000-000000000008', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000211', 880200000000211, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '3800eaf6-9a71-5241-9c28-961d7b7595b7', '036972e5-f97b-591b-95bd-eb10290c8f70', 'pay-880200000000211', 'payos_tx_880200000000211', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000211","orderCode":880200000000211,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0009-4000-8000-000000000009', 'Finished', 'Finished',
  'Lý Bảo Trâm', 'tram.ly@raceday.vn', '0914000014', DATE '2002-02-28', 'Female', '079701298',
  170, 62, 'O', 'Người thân Trâm', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100404',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:49:10+00', 2910
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '86c78856-245e-5fdf-b087-4f53e7706547', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'f1111111-0009-4000-8000-000000000009', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000212', 880200000000212, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'cd6e4017-8a57-51f1-a50c-6b63a8ed3ec9', '86c78856-245e-5fdf-b087-4f53e7706547', 'pay-880200000000212', 'payos_tx_880200000000212', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000212","orderCode":880200000000212,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'db124cd5-319d-5db7-aff8-dd6df26286f9', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0010-4000-8000-000000000010', 'Finished', 'Finished',
  'Mai Khánh Uyên', 'uyen.mai@raceday.vn', '0915000015', DATE '2000-08-16', 'Female', '079701299',
  170, 62, 'O', 'Người thân Uyên', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100405',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:51:10+00', 3020
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '38822cf8-bbfb-5204-b073-2d5f0d5b52d5', 'db124cd5-319d-5db7-aff8-dd6df26286f9', 'f1111111-0010-4000-8000-000000000010', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000213', 880200000000213, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '0b8200d5-36ba-5c4e-b943-6d9c95776ccf', '38822cf8-bbfb-5204-b073-2d5f0d5b52d5', 'pay-880200000000213', 'payos_tx_880200000000213', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000213","orderCode":880200000000213,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'e43f8788-fe56-505e-a697-715377449b73', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0014-4000-8000-000000000014', 'Finished', 'Finished',
  'Vũ Gia Bảo', 'runner14@raceday.vn', '0916000014', DATE '1992-03-15', 'Male', '079701300',
  170, 62, 'O', 'Người thân Bảo', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100406',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:53:10+00', 3130
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'a14660e8-b2c9-52ff-b2f8-e8ee8e40201c', 'e43f8788-fe56-505e-a697-715377449b73', 'f1111111-0014-4000-8000-000000000014', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000214', 880200000000214, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'f2ba8f9f-907b-5b28-ac04-5b8e4d78d69b', 'a14660e8-b2c9-52ff-b2f8-e8ee8e40201c', 'pay-880200000000214', 'payos_tx_880200000000214', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000214","orderCode":880200000000214,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '14befbf5-596a-57cc-9370-967cf34e7509', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0015-4000-8000-000000000015', 'Finished', 'Finished',
  'Nguyễn Thảo Vy', 'runner15@raceday.vn', '0916000015', DATE '1993-04-16', 'Female', '079701301',
  170, 62, 'O', 'Người thân Vy', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100407',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:55:10+00', 3240
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'ce7d4e8c-e418-5e5d-a41f-52299bab229e', '14befbf5-596a-57cc-9370-967cf34e7509', 'f1111111-0015-4000-8000-000000000015', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000215', 880200000000215, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '41656bb4-7a81-5037-aabe-5101bf9d4c51', 'ce7d4e8c-e418-5e5d-a41f-52299bab229e', 'pay-880200000000215', 'payos_tx_880200000000215', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000215","orderCode":880200000000215,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '24c9e133-9591-5efa-b051-4bda61bde0c0', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0016-4000-8000-000000000016', 'Finished', 'Finished',
  'Trần Quốc Trung', 'runner16@raceday.vn', '0916000016', DATE '1994-05-17', 'Male', '079701302',
  170, 62, 'O', 'Người thân Trung', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100408',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:57:10+00', 3350
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'e1ed1a1d-7d3a-543a-93b5-72ae82bc88a6', '24c9e133-9591-5efa-b051-4bda61bde0c0', 'f1111111-0016-4000-8000-000000000016', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000216', 880200000000216, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '8de3d95f-ebab-5383-89df-7e23e988db4d', 'e1ed1a1d-7d3a-543a-93b5-72ae82bc88a6', 'pay-880200000000216', 'payos_tx_880200000000216', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000216","orderCode":880200000000216,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '22d079fe-c1d9-5f19-90e4-a533a90f2db1', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0017-4000-8000-000000000017', 'Finished', 'Finished',
  'Lê Minh Thư', 'runner17@raceday.vn', '0916000017', DATE '1995-06-18', 'Female', '079701303',
  170, 62, 'O', 'Người thân Thư', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100409',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:59:10+00', 3460
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd5791c3f-17bc-595e-8f7d-8e0a16c3b38a', '22d079fe-c1d9-5f19-90e4-a533a90f2db1', 'f1111111-0017-4000-8000-000000000017', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000217', 880200000000217, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'e17f9d8c-9292-572e-a0e1-b394d6bc4595', 'd5791c3f-17bc-595e-8f7d-8e0a16c3b38a', 'pay-880200000000217', 'payos_tx_880200000000217', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000217","orderCode":880200000000217,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '7abd8193-4c4a-5b0b-b8c1-913a968a1287', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0018-4000-8000-000000000018', 'Confirmed', 'DNF',
  'Phạm Tuấn Kiệt', 'runner18@raceday.vn', '0916000018', DATE '1996-07-19', 'Male', '079701304',
  170, 62, 'O', 'Người thân Kiệt', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T04:00:00+00', NULL, '100410',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:00:00+00', 1100000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T04:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T04:02:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'dc056e9c-a188-5142-8957-c32242ec18d2', '7abd8193-4c4a-5b0b-b8c1-913a968a1287', 'f1111111-0018-4000-8000-000000000018', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000218', 880200000000218, NULL, TIMESTAMPTZ '2026-10-12T04:02:00+00',
  TIMESTAMPTZ '2026-10-12T04:00:00+00', TIMESTAMPTZ '2026-10-12T04:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '29225aa6-06cf-5865-b59a-d3156962f5e0', 'dc056e9c-a188-5142-8957-c32242ec18d2', 'pay-880200000000218', 'payos_tx_880200000000218', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000218","orderCode":880200000000218,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '26b7e7c1-1e36-5439-b172-8dc0e9f2e85c', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'f1111111-0019-4000-8000-000000000019', 'Cancelled', 'NotStarted',
  'Hoàng Diệu Linh', 'runner19@raceday.vn', '0916000019', DATE '1997-08-20', 'Female', '079701305',
  170, 62, 'O', 'Người thân Linh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-12T05:00:00+00', 'Hoàn tiền 100% do lỗi đồng bộ vé', NULL,
  TIMESTAMPTZ '2026-10-12T05:00:00+00', TIMESTAMPTZ '2026-10-12T05:00:00+00', 1100000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'afc3c941-457a-50d8-8937-e7bf481458a5', '26b7e7c1-1e36-5439-b172-8dc0e9f2e85c', 'f1111111-0019-4000-8000-000000000019', 1100000.00, 'VND', 'PayOS', 'Refunded',
  'PayOS', 'seed-pay-880200000000219', 880200000000219, NULL, TIMESTAMPTZ '2026-10-12T05:02:00+00',
  TIMESTAMPTZ '2026-10-12T05:00:00+00', TIMESTAMPTZ '2026-10-12T05:02:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '4e557639-89c9-55e9-84b6-245acccf3a21', 'afc3c941-457a-50d8-8937-e7bf481458a5', 'pay-880200000000219', 'payos_tx_880200000000219', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880200000000219","orderCode":880200000000219,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-10-12T05:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-12T05:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '1a26b982-dc9b-5c1a-b5eb-8a7ac4d0b343', 'afc3c941-457a-50d8-8937-e7bf481458a5', 'ref-880200000000219', 'manual_ref_880200000000219', 'refund', 'Succeeded', 1100000.00, '{"manualRefund":true}'::jsonb, TIMESTAMPTZ '2026-12-01T10:00:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '285a5e32-06df-5b14-8a56-64087c17a730', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0020-4000-8000-000000000020', 'Finished', 'Finished',
  'Đặng Nhật Nam', 'runner20@raceday.vn', '0916000020', DATE '1998-09-21', 'Male', '079701306',
  170, 62, 'O', 'Người thân Nam', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210901',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:53:00+00', 4980
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '08476790-0522-52bb-bd46-c3b5c78487ee', '285a5e32-06df-5b14-8a56-64087c17a730', 'f1111111-0020-4000-8000-000000000020', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000220', 880200000000220, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '11ce9611-4d21-5e54-80c5-c30518492e1f', '08476790-0522-52bb-bd46-c3b5c78487ee', 'pay-880200000000220', 'payos_tx_880200000000220', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000220","orderCode":880200000000220,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '06f8d1a9-e1e2-525c-a158-4e6c9ca27dc1', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0021-4000-8000-000000000021', 'Finished', 'Finished',
  'Bùi Phương Anh', 'runner21@raceday.vn', '0916000021', DATE '1999-10-22', 'Female', '079701307',
  170, 62, 'O', 'Người thân Anh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210902',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:54:00+00', 5160
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '54e76348-3648-5049-a4a6-b486c3c8c197', '06f8d1a9-e1e2-525c-a158-4e6c9ca27dc1', 'f1111111-0021-4000-8000-000000000021', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000221', 880200000000221, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '5cb40837-446c-5f46-9766-c939a5a18af3', '54e76348-3648-5049-a4a6-b486c3c8c197', 'pay-880200000000221', 'payos_tx_880200000000221', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000221","orderCode":880200000000221,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '5a78cf3e-60df-5811-aa01-f7521b1c7f77', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0022-4000-8000-000000000022', 'Finished', 'Finished',
  'Ngô Hải Đăng', 'runner22@raceday.vn', '0916000022', DATE '2000-11-23', 'Male', '079701308',
  170, 62, 'O', 'Người thân Đăng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210903',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:55:00+00', 5340
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'd6deebcd-d582-5e87-ad32-2ac3e2345b29', '5a78cf3e-60df-5811-aa01-f7521b1c7f77', 'f1111111-0022-4000-8000-000000000022', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000222', 880200000000222, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'c7140ee6-1565-5a15-bac4-7d90a7b8743b', 'd6deebcd-d582-5e87-ad32-2ac3e2345b29', 'pay-880200000000222', 'payos_tx_880200000000222', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000222","orderCode":880200000000222,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'fe2b650d-4ea4-5089-8183-481b439bcb8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0023-4000-8000-000000000023', 'Finished', 'Finished',
  'Đỗ Thu Trang', 'runner23@raceday.vn', '0916000023', DATE '2001-12-24', 'Female', '079701309',
  170, 62, 'O', 'Người thân Trang', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210904',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:56:00+00', 5520
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '4bec8b40-84f9-5342-b311-cf1ae5a82159', 'fe2b650d-4ea4-5089-8183-481b439bcb8a', 'f1111111-0023-4000-8000-000000000023', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000223', 880200000000223, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '619e9b04-272d-5a98-8f79-9dd2e3574c92', '4bec8b40-84f9-5342-b311-cf1ae5a82159', 'pay-880200000000223', 'payos_tx_880200000000223', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000223","orderCode":880200000000223,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'e53b5e40-22e2-5f9d-83e5-3f854ae5d996', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0024-4000-8000-000000000024', 'Finished', 'Finished',
  'Huỳnh Trọng Nghĩa', 'runner24@raceday.vn', '0916000024', DATE '1990-01-25', 'Male', '079701310',
  170, 62, 'O', 'Người thân Nghĩa', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210905',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:57:00+00', 5700
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '5a5c592b-7441-5da0-a321-144219c1e932', 'e53b5e40-22e2-5f9d-83e5-3f854ae5d996', 'f1111111-0024-4000-8000-000000000024', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000224', 880200000000224, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '61d5fa9e-e996-5da4-b918-70fbc4a00541', '5a5c592b-7441-5da0-a321-144219c1e932', 'pay-880200000000224', 'payos_tx_880200000000224', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000224","orderCode":880200000000224,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'c20d4cac-89e1-5b19-a9d8-3cef1edd9a87', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0025-4000-8000-000000000025', 'Finished', 'Finished',
  'Võ Kim Ngân', 'runner25@raceday.vn', '0916000025', DATE '1991-02-01', 'Female', '079701311',
  170, 62, 'O', 'Người thân Ngân', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210906',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:58:00+00', 5880
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'c015bfd9-62fc-52be-a06b-d721cd98aa1d', 'c20d4cac-89e1-5b19-a9d8-3cef1edd9a87', 'f1111111-0025-4000-8000-000000000025', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000225', 880200000000225, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '06b69212-3637-5182-9c1e-49597a1b175f', 'c015bfd9-62fc-52be-a06b-d721cd98aa1d', 'pay-880200000000225', 'payos_tx_880200000000225', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000225","orderCode":880200000000225,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '8493afe2-9d7e-5073-9bfb-50d115c38b8d', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0026-4000-8000-000000000026', 'Finished', 'Finished',
  'Phan Thành Đạt', 'runner26@raceday.vn', '0916000026', DATE '1992-03-02', 'Male', '079701312',
  170, 62, 'O', 'Người thân Đạt', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210907',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:53:00+00', 6060
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '37bcb1a7-c26c-557e-ac08-274fb5d9e21c', '8493afe2-9d7e-5073-9bfb-50d115c38b8d', 'f1111111-0026-4000-8000-000000000026', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000226', 880200000000226, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '23c1ac2c-f508-543b-8201-197a0175fc8b', '37bcb1a7-c26c-557e-ac08-274fb5d9e21c', 'pay-880200000000226', 'payos_tx_880200000000226', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000226","orderCode":880200000000226,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '5fe3bdef-a07a-58b6-93ee-5b967935648b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0027-4000-8000-000000000027', 'Finished', 'Finished',
  'Trịnh Ngọc Ánh', 'runner27@raceday.vn', '0916000027', DATE '1993-04-03', 'Female', '079701313',
  170, 62, 'O', 'Người thân Ánh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210908',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T22:30:00+00', TIMESTAMPTZ '2026-11-28T23:54:00+00', 6240
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'dc632757-eb5c-5804-be42-4a1d8a35aab0', '5fe3bdef-a07a-58b6-93ee-5b967935648b', 'f1111111-0027-4000-8000-000000000027', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000227', 880200000000227, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '09822176-cdb9-5253-9e67-4523b7f7aaec', 'dc632757-eb5c-5804-be42-4a1d8a35aab0', 'pay-880200000000227', 'payos_tx_880200000000227', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000227","orderCode":880200000000227,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '881b8df2-139a-5c3c-92f4-e7d7ff159895', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'f1111111-0028-4000-8000-000000000028', 'Confirmed', 'DNS',
  'Lý Công Hậu', 'runner28@raceday.vn', '0916000028', DATE '1994-05-04', 'Male', '079701314',
  170, 62, 'O', 'Người thân Hậu', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-14T04:00:00+00', NULL, '210909',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:00:00+00', 1600000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T05:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T05:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '03e71c0b-b6cc-5cee-a9a1-b11229b52238', '881b8df2-139a-5c3c-92f4-e7d7ff159895', 'f1111111-0028-4000-8000-000000000028', 1600000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000228', 880200000000228, NULL, TIMESTAMPTZ '2026-10-14T04:02:00+00',
  TIMESTAMPTZ '2026-10-14T04:00:00+00', TIMESTAMPTZ '2026-10-14T04:02:00+00', 'Registration', NULL, 0.00, 1600000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '0f7cbfcc-107a-5e3c-a188-a82c7e61a293', '03e71c0b-b6cc-5cee-a9a1-b11229b52238', 'pay-880200000000228', 'payos_tx_880200000000228', 'charge', 'Succeeded', 1600000.00, $j${"code":"00","data":{"id":"payos_880200000000228","orderCode":880200000000228,"amount":1600000,"amountPaid":1600000,"status":"PAID","createdAt":"2026-10-14T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-14T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '79553d6c-1813-54fc-876b-36683b7490e6', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0029-4000-8000-000000000029', 'Finished', 'Finished',
  'Dương Tường Vi', 'runner29@raceday.vn', '0916000029', DATE '1995-06-05', 'Female', '079701315',
  170, 62, 'O', 'Người thân Vi', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421251',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:10:00+00', 10440
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '987b7c7a-aff7-54d5-b7c8-cdda64badc60', '79553d6c-1813-54fc-876b-36683b7490e6', 'f1111111-0029-4000-8000-000000000029', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000229', 880200000000229, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '0f9df6c5-9a9a-5fb8-8f90-fdacd42dfd79', '987b7c7a-aff7-54d5-b7c8-cdda64badc60', 'pay-880200000000229', 'payos_tx_880200000000229', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000229","orderCode":880200000000229,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '38fbc9dc-6637-5761-834a-6e078be8d8f9', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0030-4000-8000-000000000030', 'Finished', 'Finished',
  'Tạ Quang Khải', 'runner30@raceday.vn', '0916000030', DATE '1996-07-06', 'Male', '079701316',
  170, 62, 'O', 'Người thân Khải', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421252',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:15:00+00', 10760
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '9fcfed2e-2752-59c1-9764-6d316083afd5', '38fbc9dc-6637-5761-834a-6e078be8d8f9', 'f1111111-0030-4000-8000-000000000030', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000230', 880200000000230, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '7a20fc80-c2bb-5f38-8ff7-2581b6d512d6', '9fcfed2e-2752-59c1-9764-6d316083afd5', 'pay-880200000000230', 'payos_tx_880200000000230', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000230","orderCode":880200000000230,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'f82f5901-1967-5cc9-a2b9-a18ec31d53d7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0031-4000-8000-000000000031', 'Finished', 'Finished',
  'Nguyễn Hà My', 'runner31@raceday.vn', '0916000031', DATE '1997-08-07', 'Female', '079701317',
  170, 62, 'O', 'Người thân My', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421253',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:20:00+00', 11080
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '8323b841-ab08-5975-9c74-0df5222b220e', 'f82f5901-1967-5cc9-a2b9-a18ec31d53d7', 'f1111111-0031-4000-8000-000000000031', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000231', 880200000000231, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '3951cbde-775d-5ec2-b125-997a6524e197', '8323b841-ab08-5975-9c74-0df5222b220e', 'pay-880200000000231', 'payos_tx_880200000000231', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000231","orderCode":880200000000231,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '1107f1b1-0630-56be-addc-8a4c7083ac19', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0032-4000-8000-000000000032', 'Finished', 'Finished',
  'Lương Tiến Dũng', 'runner32@raceday.vn', '0916000032', DATE '1998-09-08', 'Male', '079701318',
  170, 62, 'O', 'Người thân Dũng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421254',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:25:00+00', 11400
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '872484ad-ca1f-58dc-aa12-725300467f77', '1107f1b1-0630-56be-addc-8a4c7083ac19', 'f1111111-0032-4000-8000-000000000032', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000232', 880200000000232, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '32f3356f-76f5-5600-8193-895038a9a592', '872484ad-ca1f-58dc-aa12-725300467f77', 'pay-880200000000232', 'payos_tx_880200000000232', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000232","orderCode":880200000000232,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '7e55e14e-4ef7-596a-b88e-cdf3f8ae1366', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0033-4000-8000-000000000033', 'Finished', 'Finished',
  'Mai Hồng Nhung', 'runner33@raceday.vn', '0916000033', DATE '1999-10-09', 'Female', '079701319',
  170, 62, 'O', 'Người thân Nhung', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421255',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:30:00+00', 11720
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '8006bf5e-e28e-572d-aece-dfa685c80b25', '7e55e14e-4ef7-596a-b88e-cdf3f8ae1366', 'f1111111-0033-4000-8000-000000000033', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000233', 880200000000233, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'b2c1c8d7-8a7f-5440-a5ef-3d3bc6b6c182', '8006bf5e-e28e-572d-aece-dfa685c80b25', 'pay-880200000000233', 'payos_tx_880200000000233', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000233","orderCode":880200000000233,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'f69858df-f759-5c40-8827-84b16704b3f6', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0034-4000-8000-000000000034', 'Finished', 'Finished',
  'Châu Vĩnh Hưng', 'runner34@raceday.vn', '0916000034', DATE '2000-11-10', 'Male', '079701320',
  170, 62, 'O', 'Người thân Hưng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421256',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:35:00+00', 12040
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '58d31ab2-a255-5a9e-b9a6-169f68392481', 'f69858df-f759-5c40-8827-84b16704b3f6', 'f1111111-0034-4000-8000-000000000034', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000234', 880200000000234, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '148f88ea-3756-5fea-b697-92f8fe5aad68', '58d31ab2-a255-5a9e-b9a6-169f68392481', 'pay-880200000000234', 'payos_tx_880200000000234', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000234","orderCode":880200000000234,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '3f702a00-2812-5248-8940-dd3ee2a2845e', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0035-4000-8000-000000000035', 'Finished', 'Finished',
  'Phùng Bảo Ngọc', 'runner35@raceday.vn', '0916000035', DATE '2001-12-11', 'Female', '079701321',
  170, 62, 'O', 'Người thân Ngọc', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421257',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-29T01:40:00+00', 12360
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '3ffb0969-5f6d-5e31-ba72-3417f698225b', '3f702a00-2812-5248-8940-dd3ee2a2845e', 'f1111111-0035-4000-8000-000000000035', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000235', 880200000000235, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'c283bc83-47e5-5133-a088-be3381f00586', '3ffb0969-5f6d-5e31-ba72-3417f698225b', 'pay-880200000000235', 'payos_tx_880200000000235', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000235","orderCode":880200000000235,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '8e39cb4a-3e21-56bf-af0b-07e7f2a38ad1', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f1111111-0036-4000-8000-000000000036', 'Confirmed', 'DQ',
  'Kiều Minh Hiếu', 'runner36@raceday.vn', '0916000036', DATE '1990-01-12', 'Male', '079701322',
  170, 62, 'O', 'Người thân Hiếu', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-10-16T04:00:00+00', NULL, '421258',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:00:00+00', 2200000.00, 'regular', 'Standard',
  TIMESTAMPTZ '2026-11-28T06:00:00+00', 'a1444444-0001-4000-8000-000000000001', TIMESTAMPTZ '2026-11-28T06:05:00+00', 'a1444444-0001-4000-8000-000000000001',
  TIMESTAMPTZ '2026-11-28T22:00:00+00', TIMESTAMPTZ '2026-11-28T22:00:00+00', NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '1acfca7b-03d5-5bd5-ad5b-8d303e3e2d8f', '8e39cb4a-3e21-56bf-af0b-07e7f2a38ad1', 'f1111111-0036-4000-8000-000000000036', 2200000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880200000000236', 880200000000236, NULL, TIMESTAMPTZ '2026-10-16T04:02:00+00',
  TIMESTAMPTZ '2026-10-16T04:00:00+00', TIMESTAMPTZ '2026-10-16T04:02:00+00', 'Registration', NULL, 0.00, 2200000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '738de2bd-0f82-54b7-a409-61ed5eb23dd4', '1acfca7b-03d5-5bd5-ad5b-8d303e3e2d8f', 'pay-880200000000236', 'payos_tx_880200000000236', 'charge', 'Succeeded', 2200000.00, $j${"code":"00","data":{"id":"payos_880200000000236","orderCode":880200000000236,"amount":2200000,"amountPaid":2200000,"status":"PAID","createdAt":"2026-10-16T04:02:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-10-16T04:02:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO finance.event_ledgers (
  "Id","EventId","OrganizerUserId","EventName","Currency",
  "TicketsSold","GrossRevenue","RefundedTotal","WithdrawnTotal","PayoutPending","RefundPending","UpdatedAtUtc"
) VALUES (
  '5a9e155a-778d-5281-8af9-a9d6736ae054', 'd2000002-0000-4000-8000-000000000002', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Đà Lạt Heritage Marathon 2026', 'VND',
  35, 48900000.00, 1100000.00, 12873000.00, 0.00, 0.00, TIMESTAMPTZ '2026-12-01T10:00:00+00'
) ON CONFLICT ("EventId") DO UPDATE SET
  "TicketsSold" = EXCLUDED."TicketsSold",
  "GrossRevenue" = EXCLUDED."GrossRevenue",
  "RefundedTotal" = EXCLUDED."RefundedTotal",
  "WithdrawnTotal" = EXCLUDED."WithdrawnTotal",
  "PayoutPending" = EXCLUDED."PayoutPending",
  "RefundPending" = EXCLUDED."RefundPending",
  "UpdatedAtUtc" = NOW();

INSERT INTO finance.payout_requests (
  "Id","EventId","OrganizerUserId","EventName","Amount","Note","Status",
  "BankName","AccountNumber","AccountHolderName","Branch","TransferNote","ReceiptUrl","Bin",
  "CreatedAtUtc","UpdatedAtUtc","TransferredAtUtc"
) VALUES (
  'adc7db3c-b329-500f-b6f0-7e0ee1fe2d2e', 'd2000002-0000-4000-8000-000000000002', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceDay Đà Lạt Heritage Marathon 2026',
  12873000.00, 'Tạm ứng 30% trước giải T-4 tuần (Đà Lạt Heritage 2026)', 'Transferred',
  'MBBank', '0941239461', 'TRAN HUY HOANG', 'Chi nhánh TP.HCM', 'Tam ung Da Lat Heritage',
  'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png', '970422',
  TIMESTAMPTZ '2026-11-10T04:00:00+00', TIMESTAMPTZ '2026-11-11T09:00:00+00', TIMESTAMPTZ '2026-11-11T09:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO finance.refund_requests (
  "Id","PaymentId","RegistrationId","EventId","UserId","PaidAmount","RefundAmount","RefundPercent",
  "Reason","Status","AutoFromOrganizerReject","IsSystemErrorClaim",
  "BankName","AccountNumber","AccountHolderName","Bin","ReceiptUrl",
  "CreatedAtUtc","UpdatedAtUtc","ApprovedAtUtc","ApprovedBy","TransferredAtUtc","TransferredBy"
) VALUES
(
  '6afa8129-d993-5294-8dca-c7258269d1d0', 'afc3c941-457a-50d8-8937-e7bf481458a5', '26b7e7c1-1e36-5439-b172-8dc0e9f2e85c', 'd2000002-0000-4000-8000-000000000002', 'f1111111-0019-4000-8000-000000000019',
  1100000.00, 1100000.00, 100.00,
  'Lỗi hệ thống hết slot sau khi thanh toán thành công', 'Refunded', false, true,
  'Techcombank', '19031234567890', 'HOANG DIEU LINH', '970407', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261014051806-5da4cfca2e3c44be87617f668234bfee.png',
  TIMESTAMPTZ '2026-10-13T04:00:00+00', TIMESTAMPTZ '2026-10-14T08:00:00+00',
  TIMESTAMPTZ '2026-10-13T09:00:00+00', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', TIMESTAMPTZ '2026-10-14T08:00:00+00', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
),
(
  '931969ea-f2ae-5313-81d9-255c17ae3a1f', '37bcb1a7-c26c-557e-ac08-274fb5d9e21c', '8493afe2-9d7e-5073-9bfb-50d115c38b8d', 'd2000002-0000-4000-8000-000000000002', 'f1111111-0026-4000-8000-000000000026',
  1600000.00, 1600000.00, 100.00,
  'Hệ thống bị lỗi trừ tiền giao dịch trùng khi thanh toán vé 21KM Heritage', 'Requested', false, true,
  'Vietcombank', '0123456789', 'BUI PHUONG ANH', '970436', NULL,
  TIMESTAMPTZ '2026-12-02T04:00:00+00', TIMESTAMPTZ '2026-12-02T04:00:00+00',
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO NOTHING;

-- 7C. Sample Registrations for Open Events (Ev3, Ev4, Ev5)
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '76b75822-cd87-506e-9f8f-6d2cbc4c36be', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000005', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Confirmed', 'NotStarted',
  'Nguyễn Văn An', 'an.nguyen@raceday.vn', '0902000002', DATE '1998-05-20', 'Male', '079912498',
  170, 62, 'O', 'Người thân An', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '50001',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 390000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '9d7d252c-897f-5c64-88ff-73349cb2886c', '76b75822-cd87-506e-9f8f-6d2cbc4c36be', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 390000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880300000000301', 880300000000301, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 390000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '403f9861-a286-51ad-bdc3-c0f02c21a633', '9d7d252c-897f-5c64-88ff-73349cb2886c', 'pay-880300000000301', 'payos_tx_880300000000301', 'charge', 'Succeeded', 390000.00, $j${"code":"00","data":{"id":"payos_880300000000301","orderCode":880300000000301,"amount":390000,"amountPaid":390000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '4a139cff-3f34-5e9e-8e8e-35bbcc869ca3', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000005', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 'Confirmed', 'NotStarted',
  'Trần Văn Bình', 'binh.tran@raceday.vn', '0903000003', DATE '1999-08-12', 'Male', '079912499',
  170, 62, 'O', 'Người thân Bình', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '50002',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 390000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'eb7e9140-bd2b-5d8a-a065-ca184ffc104b', '4a139cff-3f34-5e9e-8e8e-35bbcc869ca3', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 390000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880300000000302', 880300000000302, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 390000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'ece7123c-e8cf-54d8-ba63-bd476581c95f', 'eb7e9140-bd2b-5d8a-a065-ca184ffc104b', 'pay-880300000000302', 'payos_tx_880300000000302', 'charge', 'Succeeded', 390000.00, $j${"code":"00","data":{"id":"payos_880300000000302","orderCode":880300000000302,"amount":390000,"amountPaid":390000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '7e3d17c4-397d-5207-bac2-3ae65d6a82b0', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000005', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'Confirmed', 'NotStarted',
  'Phạm Minh Dũng', 'dung.pham@raceday.vn', '0905000005', DATE '2000-11-25', 'Male', '079912500',
  170, 62, 'O', 'Người thân Dũng', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '50003',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 390000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'e4167e59-9df9-5617-9775-f3913004139c', '7e3d17c4-397d-5207-bac2-3ae65d6a82b0', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 390000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880300000000303', 880300000000303, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 390000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '34452363-dd9d-5d5c-9e68-339fa39d01c3', 'e4167e59-9df9-5617-9775-f3913004139c', 'pay-880300000000303', 'payos_tx_880300000000303', 'charge', 'Succeeded', 390000.00, $j${"code":"00","data":{"id":"payos_880300000000303","orderCode":880300000000303,"amount":390000,"amountPaid":390000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '7090c268-0953-56fb-9cc7-9044dfd0bf7b', 'd3000003-0000-4000-8000-000000000003', 'd3000003-0003-4000-8000-000000000005', 'f1111111-0001-4000-8000-000000000001', 'Confirmed', 'NotStarted',
  'Lê Thị Hoa', 'hoa.le@raceday.vn', '0906000006', DATE '1997-03-08', 'Female', '079912501',
  170, 62, 'O', 'Người thân Hoa', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '50004',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 390000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'a0fa6760-9928-5bcf-b932-c53430041e0e', '7090c268-0953-56fb-9cc7-9044dfd0bf7b', 'f1111111-0001-4000-8000-000000000001', 390000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880300000000304', 880300000000304, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 390000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'eabe4de6-6e28-5420-ab93-fccf6e259530', 'a0fa6760-9928-5bcf-b932-c53430041e0e', 'pay-880300000000304', 'payos_tx_880300000000304', 'charge', 'Succeeded', 390000.00, $j${"code":"00","data":{"id":"payos_880300000000304","orderCode":880300000000304,"amount":390000,"amountPaid":390000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO finance.event_ledgers (
  "Id","EventId","OrganizerUserId","EventName","Currency",
  "TicketsSold","GrossRevenue","RefundedTotal","WithdrawnTotal","PayoutPending","RefundPending","UpdatedAtUtc"
) VALUES (
  '552e5698-5c45-58dd-960a-21a0e343a1e8', 'd3000003-0000-4000-8000-000000000003', 'd0000002-0000-4000-8000-000000000001', 'Saigon Night Run 2027', 'VND',
  4, 1560000.00, 0.00, 0.00, 0.00, 0.00, NOW()
) ON CONFLICT ("EventId") DO UPDATE SET
  "TicketsSold" = EXCLUDED."TicketsSold", "GrossRevenue" = EXCLUDED."GrossRevenue", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '6fb918d0-4f96-55d8-b8c8-821eddd485c9', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000010', 'f1111111-0002-4000-8000-000000000002', 'Confirmed', 'NotStarted',
  'Võ Quốc Khánh', 'khanh.vo@raceday.vn', '0907000007', DATE '1996-07-19', 'Male', '079223710',
  170, 62, 'O', 'Người thân Khánh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '100001',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 650000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '1053ca0d-a4a3-5eac-9689-94eb34574420', '6fb918d0-4f96-55d8-b8c8-821eddd485c9', 'f1111111-0002-4000-8000-000000000002', 650000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880400000000401', 880400000000401, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 650000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'ee947b44-c28c-5fbb-a704-d908d726a0f5', '1053ca0d-a4a3-5eac-9689-94eb34574420', 'pay-880400000000401', 'payos_tx_880400000000401', 'charge', 'Succeeded', 650000.00, $j${"code":"00","data":{"id":"payos_880400000000401","orderCode":880400000000401,"amount":650000,"amountPaid":650000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '0042355f-fc23-530f-a6b0-78d9a1ccb246', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000010', 'f1111111-0003-4000-8000-000000000003', 'Confirmed', 'NotStarted',
  'Phạm Ngọc Lan', 'lan.pham@raceday.vn', '0908000008', DATE '2001-01-14', 'Female', '079223711',
  170, 62, 'O', 'Người thân Lan', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '100002',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 650000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'b8243559-3e5f-5ef7-855a-b22a6f4bd799', '0042355f-fc23-530f-a6b0-78d9a1ccb246', 'f1111111-0003-4000-8000-000000000003', 650000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880400000000402', 880400000000402, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 650000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'eb817f81-e84f-5986-a10b-8608252ccbfc', 'b8243559-3e5f-5ef7-855a-b22a6f4bd799', 'pay-880400000000402', 'payos_tx_880400000000402', 'charge', 'Succeeded', 650000.00, $j${"code":"00","data":{"id":"payos_880400000000402","orderCode":880400000000402,"amount":650000,"amountPaid":650000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '9107b7ef-0302-50ec-8421-be8e80fa2a7c', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000010', 'f1111111-0004-4000-8000-000000000004', 'Confirmed', 'NotStarted',
  'Đỗ Hoàng Minh', 'minh.do@raceday.vn', '0909000009', DATE '1995-09-30', 'Male', '079223712',
  170, 62, 'O', 'Người thân Minh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '100003',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 650000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '61efded2-d22f-5880-91d5-02cbb5b42afe', '9107b7ef-0302-50ec-8421-be8e80fa2a7c', 'f1111111-0004-4000-8000-000000000004', 650000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880400000000403', 880400000000403, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 650000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'e04f32b6-0f5d-5bf7-90b7-eb90d34d338f', '61efded2-d22f-5880-91d5-02cbb5b42afe', 'pay-880400000000403', 'payos_tx_880400000000403', 'charge', 'Succeeded', 650000.00, $j${"code":"00","data":{"id":"payos_880400000000403","orderCode":880400000000403,"amount":650000,"amountPaid":650000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'a5a97a8b-4305-5569-befb-1ad73617a0a0', 'd4000004-0000-4000-8000-000000000004', 'd4000004-0004-4000-8000-000000000010', 'f1111111-0005-4000-8000-000000000005', 'Confirmed', 'NotStarted',
  'Bùi Thanh Nga', 'nga.bui@raceday.vn', '0910000010', DATE '1998-12-02', 'Female', '079223713',
  170, 62, 'O', 'Người thân Nga', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '100004',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 650000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '7df9c056-a186-524e-b377-dbe84ea1a645', 'a5a97a8b-4305-5569-befb-1ad73617a0a0', 'f1111111-0005-4000-8000-000000000005', 650000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880400000000404', 880400000000404, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 650000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '554bbda9-09e9-5f34-8c17-71f4d1bcf58d', '7df9c056-a186-524e-b377-dbe84ea1a645', 'pay-880400000000404', 'payos_tx_880400000000404', 'charge', 'Succeeded', 650000.00, $j${"code":"00","data":{"id":"payos_880400000000404","orderCode":880400000000404,"amount":650000,"amountPaid":650000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO finance.event_ledgers (
  "Id","EventId","OrganizerUserId","EventName","Currency",
  "TicketsSold","GrossRevenue","RefundedTotal","WithdrawnTotal","PayoutPending","RefundPending","UpdatedAtUtc"
) VALUES (
  '7f154c46-5c42-56d7-b0cb-d0c8d687fcf8', 'd4000004-0000-4000-8000-000000000004', 'd0000002-0000-4000-8000-000000000001', 'Hanoi West Lake Half Marathon 2027', 'VND',
  4, 2600000.00, 0.00, 0.00, 0.00, 0.00, NOW()
) ON CONFLICT ("EventId") DO UPDATE SET
  "TicketsSold" = EXCLUDED."TicketsSold", "GrossRevenue" = EXCLUDED."GrossRevenue", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'ab275ed0-1a5b-5806-b849-08e07b7a9ab7', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000021', 'f1111111-0006-4000-8000-000000000006', 'Confirmed', 'NotStarted',
  'Hoàng Văn Phúc', 'phuc.hoang@raceday.vn', '0911000011', DATE '1994-04-22', 'Male', '079434921',
  170, 62, 'O', 'Người thân Phúc', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '210001',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 1100000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'b7827125-eea4-55e3-83f8-a17baafb8a69', 'ab275ed0-1a5b-5806-b849-08e07b7a9ab7', 'f1111111-0006-4000-8000-000000000006', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880500000000501', 880500000000501, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '79e39aae-76c4-57bd-847e-2966f363527a', 'b7827125-eea4-55e3-83f8-a17baafb8a69', 'pay-880500000000501', 'payos_tx_880500000000501', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880500000000501","orderCode":880500000000501,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'eba2429f-be52-5ab2-b1c6-643bba815b08', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000021', 'f1111111-0007-4000-8000-000000000007', 'Confirmed', 'NotStarted',
  'Đào Mỹ Quỳnh', 'quynh.dao@raceday.vn', '0912000012', DATE '1999-06-11', 'Female', '079434922',
  170, 62, 'O', 'Người thân Quỳnh', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '210002',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 1100000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '0857da60-8d9d-52c5-86f0-f2caa4266418', 'eba2429f-be52-5ab2-b1c6-643bba815b08', 'f1111111-0007-4000-8000-000000000007', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880500000000502', 880500000000502, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'cba07ca3-477f-5e4b-b012-b35e48e7ddb5', '0857da60-8d9d-52c5-86f0-f2caa4266418', 'pay-880500000000502', 'payos_tx_880500000000502', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880500000000502","orderCode":880500000000502,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  '71589153-dbb9-5fbc-8b97-c81e4bdb81cb', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000021', 'f1111111-0008-4000-8000-000000000008', 'Confirmed', 'NotStarted',
  'Ngô Đức Sơn', 'son.ngo@raceday.vn', '0913000013', DATE '1993-10-05', 'Male', '079434923',
  170, 62, 'O', 'Người thân Sơn', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '210003',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 1100000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  '2dc3db5a-c531-525a-a462-e01a12e931c7', '71589153-dbb9-5fbc-8b97-c81e4bdb81cb', 'f1111111-0008-4000-8000-000000000008', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880500000000503', 880500000000503, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  '501193dd-62a6-55e4-9337-40d1997d9b22', '2dc3db5a-c531-525a-a462-e01a12e931c7', 'pay-880500000000503', 'payos_tx_880500000000503', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880500000000503","orderCode":880500000000503,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO event.event_registrations (
  "Id","EventId","DistanceId","UserId","Status","RaceStatus",
  "FullName","Email","Phone","DateOfBirth","Gender","IdNumber",
  "HeightCm","WeightKg","BloodType","EmergencyName","EmergencyPhone",
  "ShirtType","ShirtSize","ShirtColor","MedicalCodesJson",
  "LiabilityAccepted","LiabilityAcceptedAtUtc","RejectionReason","BibNumber",
  "CreatedAtUtc","UpdatedAtUtc","QuotedAmount","QuotedPhaseKey","QuotedPhaseName",
  "CheckedInAtUtc","CheckedInByUserId","KitCollectedAtUtc","KitCollectedByUserId",
  "StartedAtUtc","StartChipAtUtc","FinishedAtUtc","ResultSeconds"
) VALUES (
  'fb70d92a-92a9-5b16-9561-0aac940940dd', 'd5000005-0000-4000-8000-000000000005', 'd5000005-0005-4000-8000-000000000021', 'f1111111-0009-4000-8000-000000000009', 'Confirmed', 'NotStarted',
  'Lý Bảo Trâm', 'tram.ly@raceday.vn', '0914000014', DATE '2002-02-28', 'Female', '079434924',
  170, 62, 'O', 'Người thân Trâm', '0909111222',
  'Singlet', 'M', 'Cam RaceDay', $j$[]$j$::jsonb,
  true, TIMESTAMPTZ '2026-12-01T04:00:00+00', NULL, '210004',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:00:00+00', 1100000.00, 'regular', 'Standard',
  NULL, NULL, NULL, NULL,
  NULL, NULL, NULL, NULL
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status",
  "RaceStatus" = EXCLUDED."RaceStatus",
  "BibNumber" = EXCLUDED."BibNumber",
  "CheckedInAtUtc" = EXCLUDED."CheckedInAtUtc",
  "KitCollectedAtUtc" = EXCLUDED."KitCollectedAtUtc",
  "StartedAtUtc" = EXCLUDED."StartedAtUtc",
  "StartChipAtUtc" = EXCLUDED."StartChipAtUtc",
  "FinishedAtUtc" = EXCLUDED."FinishedAtUtc",
  "ResultSeconds" = EXCLUDED."ResultSeconds",
  "UpdatedAtUtc" = NOW();
INSERT INTO payment.payments (
  "Id","RegistrationId","UserId","Amount","Currency","PaymentMethod","Status",
  "PaymentGateway","TransactionReference","OrderCode","CheckoutUrl","PaidAtUtc",
  "CreatedAtUtc","UpdatedAtUtc","Purpose","ReferenceId","DiscountAmount","ListAmount"
) VALUES (
  'eaabfd43-aedc-5c8c-bb55-cfc55467dcb6', 'fb70d92a-92a9-5b16-9561-0aac940940dd', 'f1111111-0009-4000-8000-000000000009', 1100000.00, 'VND', 'PayOS', 'Paid',
  'PayOS', 'seed-pay-880500000000504', 880500000000504, NULL, TIMESTAMPTZ '2026-12-01T04:03:00+00',
  TIMESTAMPTZ '2026-12-01T04:00:00+00', TIMESTAMPTZ '2026-12-01T04:03:00+00', 'Registration', NULL, 0.00, 1100000.00
) ON CONFLICT ("Id") DO UPDATE SET "Status" = EXCLUDED."Status", "Amount" = EXCLUDED."Amount";

INSERT INTO payment.payment_transactions (
  "Id","PaymentId","TransactionCode","GatewayTransactionId","TransactionType","Status","Amount","RawResponseJson","CreatedAtUtc"
) VALUES (
  'f04b582f-532e-55d1-82aa-3893b9e42f53', 'eaabfd43-aedc-5c8c-bb55-cfc55467dcb6', 'pay-880500000000504', 'payos_tx_880500000000504', 'charge', 'Succeeded', 1100000.00, $j${"code":"00","data":{"id":"payos_880500000000504","orderCode":880500000000504,"amount":1100000,"amountPaid":1100000,"status":"PAID","createdAt":"2026-12-01T04:03:00+00"}}$j$::jsonb, TIMESTAMPTZ '2026-12-01T04:03:00+00'
) ON CONFLICT ("TransactionCode") DO NOTHING;
INSERT INTO finance.event_ledgers (
  "Id","EventId","OrganizerUserId","EventName","Currency",
  "TicketsSold","GrossRevenue","RefundedTotal","WithdrawnTotal","PayoutPending","RefundPending","UpdatedAtUtc"
) VALUES (
  '77131d36-5de0-517d-9ae0-1b793e335709', 'd5000005-0000-4000-8000-000000000005', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'Da Nang Coastal Marathon 2027', 'VND',
  4, 4400000.00, 0.00, 0.00, 0.00, 0.00, NOW()
) ON CONFLICT ("EventId") DO UPDATE SET
  "TicketsSold" = EXCLUDED."TicketsSold", "GrossRevenue" = EXCLUDED."GrossRevenue", "UpdatedAtUtc" = NOW();

UPDATE event.event_distances
SET "RegisteredCount" = (
  SELECT count(*) FROM event.event_registrations r
  WHERE r."DistanceId" = event.event_distances."Id"
    AND r."Status" IN ('PendingPayment','PendingApproval','Confirmed','Finished')
)
WHERE "EventId" IN ('d1000001-0000-4000-8000-000000000001', 'd2000002-0000-4000-8000-000000000002', 'd3000003-0000-4000-8000-000000000003', 'd4000004-0000-4000-8000-000000000004', 'd5000005-0000-4000-8000-000000000005');

-- 8. Prizes & Prize Awards (Event 1 setup + Event 2 full 4-status workflow)
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('cb0ca10e-f38f-5e97-b3a3-cf4ea2d23513', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Male', 1, 'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('c9fd9631-dfa7-5a23-8431-e63c41e86b78', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Male', 2, 'Top 2', 1800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('88581b55-eefe-5e5d-ad7f-3e6f250f17f8', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Male', 3, 'Top 3', 1200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('b04cb427-5731-50c2-98e9-c73dd751c0a9', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Female', 1, 'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('539665a6-5062-5516-bccd-02d989a42611', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Female', 2, 'Top 2', 1800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('71c7e201-ec32-5bca-8f6e-1c35798493cc', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000005', 'Female', 3, 'Top 3', 1200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('ed1379e7-b67b-522e-a840-9662931dbf69', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Male', 1, 'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('c3f5e2db-af13-5e5e-851b-094853660995', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Male', 2, 'Top 2', 3000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('353c0609-e7a0-56ba-8bb4-1888a68fc744', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Male', 3, 'Top 3', 2000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('c7a09e41-bf5d-5dfb-b11a-5a9fe2c1b83a', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Female', 1, 'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('3555d2b2-d17d-5237-9918-d7e83e06932a', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Female', 2, 'Top 2', 3000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('1c5c7612-f2b6-558a-a3ec-857458169c7d', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'Female', 3, 'Top 3', 2000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('4f89d9cb-703c-580c-a0e0-490aac5dce24', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Male', 1, 'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('a4d6f4cf-ba7e-5f05-ad34-799db8274378', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Male', 2, 'Top 2', 4800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('b624c8ed-b64d-5577-bc45-ae451ccb07a6', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Male', 3, 'Top 3', 3200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('6a0c5b17-cda1-54fa-95fc-e20977d4ec2b', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Female', 1, 'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('79e35b61-3422-5a0d-a239-ae34261e592d', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Female', 2, 'Top 2', 4800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('dc71e643-b3cc-555b-b11a-3e231bd9ced3', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'Female', 3, 'Top 3', 3200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('97037815-a573-593c-8f6c-103d30ea3808', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Male', 1, 'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('d09e5c7f-b50d-5c36-883e-b69c43e01d82', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Male', 2, 'Top 2', 1800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('e6258d47-cbea-5d6a-8e5a-785a105d99b3', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Male', 3, 'Top 3', 1200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('82d0c01f-0073-5146-a4de-0b07e0bed190', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Female', 1, 'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('f572f1d6-6a1a-5ca9-be22-8dcaccbbbe19', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Female', 2, 'Top 2', 1800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('7dc3ea0d-6b70-5617-99c1-783af84316a9', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'Female', 3, 'Top 3', 1200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('415da565-ece6-50bb-b987-718bafa788c3', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Male', 1, 'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('b4f5254f-d238-5c9c-8b86-a1c161f6a485', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Male', 2, 'Top 2', 3000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('bd146350-360a-5306-b002-ac7f3b67692e', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Male', 3, 'Top 3', 2000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('a26b1da6-a1b1-5cca-aa00-cb182140f45b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Female', 1, 'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('0b90cb40-115a-5ff9-9dfc-1545c9b7ce21', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Female', 2, 'Top 2', 3000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('337fee4e-cc28-5e00-9934-6a884db534fc', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'Female', 3, 'Top 3', 2000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('eb4da76b-5274-5816-b6ee-2e3be854bd1f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Male', 1, 'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('a0f0f3e1-d22a-5abf-b4b0-6cc478a65398', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Male', 2, 'Top 2', 4800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('323eaa43-99f5-55c1-ae8b-dd4c210cbeac', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Male', 3, 'Top 3', 3200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('1707f243-d86a-5d23-80af-61e54edefc00', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Female', 1, 'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('3338d2e2-6488-506a-88b9-27ce6a2561a3', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Female', 2, 'Top 2', 4800000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('83092b14-3eb3-5e07-8214-c75103de7737', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'Female', 3, 'Top 3', 3200000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('58552a28-107c-5b19-8334-53b1f984c5c5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Male', 1, 'Top 1', 15000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('f2a372da-587e-5120-bc5f-af8cf1669670', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Male', 2, 'Top 2', 9000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('1314bcb1-6abc-581c-89a0-3c791f81dbe2', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Male', 3, 'Top 3', 6000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('6c9cdfce-c1c3-5d67-9a82-8c194e0831cc', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Female', 1, 'Top 1', 15000000.00, 'Cúp vô địch + Huy chương vàng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('2927885d-1e8e-571e-a68b-70a21bc44e87', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Female', 2, 'Top 2', 9000000.00, 'Huy chương bạc', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prizes ("Id","EventId","DistanceId","Gender","Rank","Title","Amount","Reward","CreatedAtUtc")
VALUES ('3c3598f0-9037-5809-b554-786717b9d0b7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'Female', 3, 'Top 3', 6000000.00, 'Huy chương đồng', TIMESTAMPTZ '2026-11-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '7957ad6f-3cb3-5334-9b0c-5910cac17b10', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '82d0c01f-0073-5146-a4de-0b07e0bed190', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'f1111111-0001-4000-8000-000000000001', 'Female', 1,
  'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', 'Received', 'Vietcombank', '0123456789', 'LÊ THỊ HOA', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, TIMESTAMPTZ '2026-12-01T12:00:00+00', NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '407df3ec-93c4-58fd-a4c7-5d607a2ce397', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f572f1d6-6a1a-5ca9-be22-8dcaccbbbe19', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'f1111111-0003-4000-8000-000000000003', 'Female', 2,
  'Top 2', 1800000.00, 'Huy chương bạc', 'Paid', 'MBBank', '0941122334', 'PHẠM NGỌC LAN', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-02T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '27ad6322-85b1-52e6-9886-0ad6bcaccc9e', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '7dc3ea0d-6b70-5617-99c1-783af84316a9', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'f1111111-0005-4000-8000-000000000005', 'Female', 3,
  'Top 3', 1200000.00, 'Huy chương đồng', 'Notified', 'ACB', '6868123456', 'BÙI THANH NGA', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'ff9ecfcd-ca7e-51ef-b9f4-9f0ef9836160', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '97037815-a573-593c-8f6c-103d30ea3808', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Male', 1,
  'Top 1', 3000000.00, 'Cúp vô địch + Huy chương vàng', 'Notified', NULL, NULL, NULL, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'f4fedead-04b7-5cba-8746-8685ffc1443d', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'd09e5c7f-b50d-5c36-883e-b69c43e01d82', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'cccccccc-cccc-cccc-cccc-cccccccccccc', 'Male', 2,
  'Top 2', 1800000.00, 'Huy chương bạc', 'NotReceived', 'TPBank', '0099887766', 'TRẦN VĂN BÌNH', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T09:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-12-03T10:00:00+00', 1, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '179d5f61-8990-54cc-8c1d-286dba164077', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e6258d47-cbea-5d6a-8e5a-785a105d99b3', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', 'Male', 3,
  'Top 3', 1200000.00, 'Huy chương đồng', 'Received', 'Vietcombank', '0123456789', 'PHẠM MINH DŨNG', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, TIMESTAMPTZ '2026-12-01T12:00:00+00', NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'da657fec-02d8-5b73-80b9-6de522cc3c33', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'a26b1da6-a1b1-5cca-aa00-cb182140f45b', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'f1111111-0007-4000-8000-000000000007', 'Female', 1,
  'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', 'Paid', 'MBBank', '0941122334', 'ĐÀO MỸ QUỲNH', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-02T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '07a31ff3-e5c6-5c96-888d-6c74d6195555', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '0b90cb40-115a-5ff9-9dfc-1545c9b7ce21', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'f1111111-0009-4000-8000-000000000009', 'Female', 2,
  'Top 2', 3000000.00, 'Huy chương bạc', 'Notified', 'ACB', '6868123456', 'LÝ BẢO TRÂM', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'b16ac0a9-e63f-5939-9355-29be53bfbde0', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '337fee4e-cc28-5e00-9934-6a884db534fc', 'db124cd5-319d-5db7-aff8-dd6df26286f9', 'f1111111-0010-4000-8000-000000000010', 'Female', 3,
  'Top 3', 2000000.00, 'Huy chương đồng', 'Notified', NULL, NULL, NULL, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '8b530b94-f787-58b5-a832-e6f8a64721c0', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '415da565-ece6-50bb-b987-718bafa788c3', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'f1111111-0006-4000-8000-000000000006', 'Male', 1,
  'Top 1', 5000000.00, 'Cúp vô địch + Huy chương vàng', 'NotReceived', 'TPBank', '0099887766', 'HOÀNG VĂN PHÚC', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T09:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-12-03T10:00:00+00', 1, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '28e399ca-95b0-5e06-a0e6-1dcc45948e0d', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'b4f5254f-d238-5c9c-8b86-a1c161f6a485', 'f230ff01-4d78-5913-9735-5e4404462df7', 'f1111111-0008-4000-8000-000000000008', 'Male', 2,
  'Top 2', 3000000.00, 'Huy chương bạc', 'Received', 'Vietcombank', '0123456789', 'NGÔ ĐỨC SƠN', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, TIMESTAMPTZ '2026-12-01T12:00:00+00', NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'ff32bcec-d07b-5cd1-97b3-d51358db4ea7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'bd146350-360a-5306-b002-ac7f3b67692e', 'e43f8788-fe56-505e-a697-715377449b73', 'f1111111-0014-4000-8000-000000000014', 'Male', 3,
  'Top 3', 2000000.00, 'Huy chương đồng', 'Paid', 'MBBank', '0941122334', 'VŨ GIA BẢO', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-02T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '2449655a-08e3-5698-ae04-aa6aee9b4677', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', '1707f243-d86a-5d23-80af-61e54edefc00', '06f8d1a9-e1e2-525c-a158-4e6c9ca27dc1', 'f1111111-0021-4000-8000-000000000021', 'Female', 1,
  'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', 'Notified', 'ACB', '6868123456', 'BÙI PHƯƠNG ANH', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '33211c49-b390-5912-a533-400853854677', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', '3338d2e2-6488-506a-88b9-27ce6a2561a3', 'fe2b650d-4ea4-5089-8183-481b439bcb8a', 'f1111111-0023-4000-8000-000000000023', 'Female', 2,
  'Top 2', 4800000.00, 'Huy chương bạc', 'Notified', NULL, NULL, NULL, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '4d4fb29f-1835-5f2b-8344-f922c316fc07', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', '83092b14-3eb3-5e07-8214-c75103de7737', 'c20d4cac-89e1-5b19-a9d8-3cef1edd9a87', 'f1111111-0025-4000-8000-000000000025', 'Female', 3,
  'Top 3', 3200000.00, 'Huy chương đồng', 'NotReceived', 'TPBank', '0099887766', 'VÕ KIM NGÂN', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T09:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-12-03T10:00:00+00', 1, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '85667896-e936-5015-a200-90a2cf3d3c9c', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'eb4da76b-5274-5816-b6ee-2e3be854bd1f', '285a5e32-06df-5b14-8a56-64087c17a730', 'f1111111-0020-4000-8000-000000000020', 'Male', 1,
  'Top 1', 8000000.00, 'Cúp vô địch + Huy chương vàng', 'Received', 'Vietcombank', '0123456789', 'ĐẶNG NHẬT NAM', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, TIMESTAMPTZ '2026-12-01T12:00:00+00', NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '61561adc-f7dd-58fc-83ef-6eba2df54a15', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', 'a0f0f3e1-d22a-5abf-b4b0-6cc478a65398', '5a78cf3e-60df-5811-aa01-f7521b1c7f77', 'f1111111-0022-4000-8000-000000000022', 'Male', 2,
  'Top 2', 4800000.00, 'Huy chương bạc', 'Paid', 'MBBank', '0941122334', 'NGÔ HẢI ĐĂNG', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-02T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '891ba103-5b38-5984-ad75-8dc2d7388970', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000021', '323eaa43-99f5-55c1-ae8b-dd4c210cbeac', 'e53b5e40-22e2-5f9d-83e5-3f854ae5d996', 'f1111111-0024-4000-8000-000000000024', 'Male', 3,
  'Top 3', 3200000.00, 'Huy chương đồng', 'Notified', 'ACB', '6868123456', 'HUỲNH TRỌNG NGHĨA', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '5e5e0191-8118-5369-a299-ed00369fd379', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '6c9cdfce-c1c3-5d67-9a82-8c194e0831cc', '79553d6c-1813-54fc-876b-36683b7490e6', 'f1111111-0029-4000-8000-000000000029', 'Female', 1,
  'Top 1', 15000000.00, 'Cúp vô địch + Huy chương vàng', 'Notified', NULL, NULL, NULL, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '9cd1e920-7f61-5bc1-9495-803c83d54406', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '2927885d-1e8e-571e-a68b-70a21bc44e87', 'f82f5901-1967-5cc9-a2b9-a18ec31d53d7', 'f1111111-0031-4000-8000-000000000031', 'Female', 2,
  'Top 2', 9000000.00, 'Huy chương bạc', 'NotReceived', 'TPBank', '0099887766', 'NGUYỄN HÀ MY', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T09:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', TIMESTAMPTZ '2026-12-03T10:00:00+00', 1, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'adf2f072-3c2e-54c3-b3c1-215e5d1281f1', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '3c3598f0-9037-5809-b554-786717b9d0b7', '7e55e14e-4ef7-596a-b88e-cdf3f8ae1366', 'f1111111-0033-4000-8000-000000000033', 'Female', 3,
  'Top 3', 6000000.00, 'Huy chương đồng', 'Received', 'Vietcombank', '0123456789', 'MAI HỒNG NHUNG', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-01T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, TIMESTAMPTZ '2026-12-01T12:00:00+00', NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  'ab2b9896-0eb1-5918-bab9-e7c84fa5fbbd', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '58552a28-107c-5b19-8334-53b1f984c5c5', '38fbc9dc-6637-5761-834a-6e078be8d8f9', 'f1111111-0030-4000-8000-000000000030', 'Male', 1,
  'Top 1', 15000000.00, 'Cúp vô địch + Huy chương vàng', 'Paid', 'MBBank', '0941122334', 'TẠ QUANG KHẢI', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-12-02T08:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '28212311-9ae7-56f5-a986-018ffc0c1ee1', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', 'f2a372da-587e-5120-bc5f-af8cf1669670', '1107f1b1-0630-56be-addc-8a4c7083ac19', 'f1111111-0032-4000-8000-000000000032', 'Male', 2,
  'Top 2', 9000000.00, 'Huy chương bạc', 'Notified', 'ACB', '6868123456', 'LƯƠNG TIẾN DŨNG', TIMESTAMPTZ '2026-11-30T10:00:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_prize_awards (
  "Id","EventId","DistanceId","PrizeId","RegistrationId","RunnerUserId","Gender","Rank",
  "Title","Amount","Reward","Status","BankName","BankAccountNumber","BankAccountHolder","BankUpdatedAtUtc",
  "NotifiedAtUtc","PaidAtUtc","PaidByUserId","NotReceivedAtUtc","NotReceivedCount","ReceivedAtUtc","UpdatedAtUtc"
) VALUES (
  '3dbe49f8-e871-5646-951a-fc47f9b16e0d', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000042', '1314bcb1-6abc-581c-89a0-3c791f81dbe2', 'f69858df-f759-5c40-8827-84b16704b3f6', 'f1111111-0034-4000-8000-000000000034', 'Male', 3,
  'Top 3', 6000000.00, 'Huy chương đồng', 'Notified', NULL, NULL, NULL, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', NULL, NULL, NULL, 0, NULL, NOW()
) ON CONFLICT ("Id") DO NOTHING;

-- 9. Staff Assignments (Active cho Race-staff & Photographer tren Ev1 + Ev2)
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '949013f1-d412-54ab-bc4a-221cb3b18315', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Nguyễn Điều Phối Một', 'coord1@raceday.vn', '0911000001', 'a1444444-0001-4000-8000-000000000001',
  'map:d1000001-0001-4000-8000-000000000005:cp-0', '5KM Sunset Run — Xuất phát · 0km', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000005:cp-0","stationLabel":"5KM Sunset Run — Xuất phát · 0km"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '9f31aab9-2c02-53ac-884b-a9b74f00b2ab', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Trần Điều Phối Hai', 'coord2@raceday.vn', '0911000002', 'a1444444-0002-4000-8000-000000000002',
  'map:d1000001-0001-4000-8000-000000000005:cp-1.682', '5KM Sunset Run — Trạm tiếp nước 1.682km', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000005:cp-1.682","stationLabel":"5KM Sunset Run — Trạm tiếp nước 1.682km"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '8bde7424-6422-5cf3-b24a-6e6e5013d461', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Ngô Tình Nguyện Một', 'vol1@raceday.vn', '0913000001', 'a1666666-0001-4000-8000-000000000001',
  'map:d1000001-0001-4000-8000-000000000005:cp-5.046', '5KM Sunset Run — Vạch đích 5.046km', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000005:cp-5.046","stationLabel":"5KM Sunset Run — Vạch đích 5.046km"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'a2b6f214-a4c1-5cae-8e1d-fe0611357043', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Đỗ Tình Nguyện Hai', 'vol2@raceday.vn', '0913000002', 'a1666666-0002-4000-8000-000000000002',
  'map:d1000001-0001-4000-8000-000000000010:cp-2.5', '10KM Competitive — Trạm tiếp nước 2.5km', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000010:cp-2.5","stationLabel":"10KM Competitive — Trạm tiếp nước 2.5km"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '4cd9ba8e-633d-5470-a26d-a7d77ea5626d', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Lê Điều Phối Ba', 'coord3@raceday.vn', '0911000003', 'a1444444-0003-4000-8000-000000000003',
  'duty:broom', 'Xe chốt đoàn', $j$[{"stationId":"duty:broom","stationLabel":"Xe chốt đoàn"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '91c55ee3-fa43-5b4c-b85d-848b5d25f0f5', 'd1000001-0000-4000-8000-000000000001', 'RaceStaff', 'Active', 'Phạm Điều Phối Bốn', 'coord4@raceday.vn', '0911000004', 'a1444444-0004-4000-8000-000000000004',
  'duty:float', 'Cơ động dọc đường chạy', $j$[{"stationId":"duty:float","stationLabel":"Cơ động dọc đường chạy"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '34f33371-14e1-51e5-968c-d04f8c535c8e', 'd1000001-0000-4000-8000-000000000001', 'Photographer', 'Active', 'Hoàng Ảnh Một', 'photo1@raceday.vn', '0912000001', 'a1555555-0001-4000-8000-000000000001',
  'map:d1000001-0001-4000-8000-000000000005:cp-5.046', 'Khu vực Vạch đích Thủ Thiêm', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000005:cp-5.046","stationLabel":"Khu vực Vạch đích Thủ Thiêm"},{"stationId":"duty:float","stationLabel":"Cơ động dọc đường chạy"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '749cef79-1473-5953-9cc7-8c2f1a658833', 'd1000001-0000-4000-8000-000000000001', 'Photographer', 'Active', 'Vũ Ảnh Hai', 'photo2@raceday.vn', '0912000002', 'a1555555-0002-4000-8000-000000000002',
  'map:d1000001-0001-4000-8000-000000000010:cp-2.5', 'Trạm tiếp nước 10KM', $j$[{"stationId":"map:d1000001-0001-4000-8000-000000000010:cp-2.5","stationLabel":"Trạm tiếp nước 10KM"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'a2a473e2-7acf-51db-825b-23a2f512413c', 'd2000002-0000-4000-8000-000000000002', 'Photographer', 'Active', 'Hoàng Ảnh Một', 'photo1@raceday.vn', '0912000001', 'a1555555-0001-4000-8000-000000000001',
  'map:d2000002-0002-4000-8000-000000000010:cp-5', 'Thung Lũng Tình Yêu — Đà Lạt', $j$[{"stationId":"map:d2000002-0002-4000-8000-000000000010:cp-5","stationLabel":"Thung Lũng Tình Yêu — Đà Lạt"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();
INSERT INTO event.event_staff_members (
  "Id","EventId","Role","Status","FullName","Email","Phone","UserId",
  "StationId","StationLabel","StationsJson","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'ab8e2725-aff9-5128-9735-72e3040de55d', 'd2000002-0000-4000-8000-000000000002', 'Photographer', 'Active', 'Vũ Ảnh Hai', 'photo2@raceday.vn', '0912000002', 'a1555555-0002-4000-8000-000000000002',
  'duty:float', 'Cung đường Hồ Xuân Hương', $j$[{"stationId":"duty:float","stationLabel":"Cung đường Hồ Xuân Hương"}]$j$::jsonb, TIMESTAMPTZ '2026-11-15T00:00:00+00', NOW()
) ON CONFLICT ("Id") DO UPDATE SET
  "Status" = EXCLUDED."Status", "StationId" = EXCLUDED."StationId",
  "StationLabel" = EXCLUDED."StationLabel", "StationsJson" = EXCLUDED."StationsJson", "UpdatedAtUtc" = NOW();

-- Dam bao coord1..vol2 khong bi auto-accept lai o Grand Marathon khi login (giu EV1 hom nay o vi tri #1)
UPDATE event.event_staff_members
SET "Status" = 'Active', "UpdatedAtUtc" = TIMESTAMPTZ '2026-12-08T15:20:50+00'
WHERE "EventId" = 'b8fdd6c9-c6a6-44d9-9958-a98c8094fba8'
  AND "Email" IN ('coord1@raceday.vn', 'coord2@raceday.vn', 'vol1@raceday.vn', 'vol2@raceday.vn');

-- 10. Photos, PhotoTags (BIB OCR), & PhotoDisputes
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'c5735751-35a5-5bd2-a02a-3a4624833a3e', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-05a83df3edc642e5865c3ad4d0e46fa6.jpg', 'saigon_race_001.jpg', 'image/jpeg', 320000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-001', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('387abe06-0e35-5b80-b12c-660fc1d2d3d9', 'c5735751-35a5-5bd2-a02a-3a4624833a3e', '50001', 0.94, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2351f3c1-d190-57d6-9bac-a12b7dd52c5b', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-ed9fa5d1212d451eb227d6c68e95acf3.jpg', 'saigon_race_002.jpg', 'image/jpeg', 335000,
  'Vạch đích Thủ Thiêm', 'ManualCorrected', 'ocr-ev1-002', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('0235726e-7f9c-5622-94ad-393a164bd426', '2351f3c1-d190-57d6-9bac-a12b7dd52c5b', '50002', 1.0, '[320,410,480,490]', 'Manual')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'ce7ef379-cdd8-58c4-9e5f-833d76f6326e', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-d96536ecad0d431597697756fb66b779.jpg', 'saigon_race_003.jpg', 'image/jpeg', 350000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-003', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('28ded3a6-3ff9-52d9-a861-f55c7f75b813', 'ce7ef379-cdd8-58c4-9e5f-833d76f6326e', '50003', 0.94, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'cd836262-d856-5cb8-bc37-00c7e9856cce', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203017-3382baec195a4ff2a407aca5c54487c0.jpg', 'saigon_race_004.jpg', 'image/jpeg', 365000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-004', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('3be0f1e8-635c-564f-ace5-3bc18a9a4443', 'cd836262-d856-5cb8-bc37-00c7e9856cce', '50004', 0.94, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '63a7194b-6926-5db7-95e7-5f4e640717a2', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203009-fe1d7304ce414ad4985d18d07b2cc840.jpg', 'saigon_race_005.jpg', 'image/jpeg', 380000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-005', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('50414be6-3f6f-5ed7-8cdf-9f3b0a116536', '63a7194b-6926-5db7-95e7-5f4e640717a2', '50005', 0.94, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '08d6b11e-77ef-58ab-8eb1-fff349db0266', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-af1ab98fddb94c5bad2f6bf1d01c3f5d.jpg', 'saigon_race_006.jpg', 'image/jpeg', 395000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-006', true, TIMESTAMPTZ '2026-12-09T01:45:00+00',
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('4540d3b7-738e-5e81-8547-c1906afff831', '08d6b11e-77ef-58ab-8eb1-fff349db0266', '50006', 0.94, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '6765c003-c385-58ab-a82b-1b3999f56811', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-aba67d5e79c14ec6b4d7b62d861caf70.jpg', 'saigon_race_007.jpg', 'image/jpeg', 410000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-007', false, NULL,
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('1bc73edd-b9c0-5f8a-a52e-d98d77eb67f1', '6765c003-c385-58ab-a82b-1b3999f56811', '50007', 0.91, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'e6af1b2e-a683-5783-9f5e-640a59779425', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-05a83df3edc642e5865c3ad4d0e46fa6.jpg', 'saigon_race_008.jpg', 'image/jpeg', 425000,
  'Vạch đích Thủ Thiêm', 'Matched', 'ocr-ev1-008', false, NULL,
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('2f601b3d-eddb-5027-a879-65c1780b11b7', 'e6af1b2e-a683-5783-9f5e-640a59779425', '50008', 0.91, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '39acdb42-e9df-5109-bf8f-072e56287fb0', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-ed9fa5d1212d451eb227d6c68e95acf3.jpg', 'saigon_race_009.jpg', 'image/jpeg', 440000,
  'Vạch đích Thủ Thiêm', 'NeedsReview', 'ocr-ev1-009', false, NULL,
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('83ba396f-aec4-51fd-9fbc-79624c21b3f2', '39acdb42-e9df-5109-bf8f-072e56287fb0', '50009', 0.54, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'c78963a1-cd34-533d-bec3-b436c37bf223', 'd1000001-0000-4000-8000-000000000001', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-d96536ecad0d431597697756fb66b779.jpg', 'saigon_race_010.jpg', 'image/jpeg', 455000,
  'Vạch đích Thủ Thiêm', 'NeedsReview', 'ocr-ev1-010', false, NULL,
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('99ffd445-a7e0-5b8a-b186-87b8487a3e2b', 'c78963a1-cd34-533d-bec3-b436c37bf223', '50010', 0.54, '[320,410,480,490]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'c64a5190-fcff-5224-a218-88700dec665f', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-05a83df3edc642e5865c3ad4d0e46fa6.jpg', 'dalat_heritage_001.jpg', 'image/jpeg', 360000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-001', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('41d13715-fa30-5f55-9294-9cadaaccfc94', 'c64a5190-fcff-5224-a218-88700dec665f', '50001', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'e2157542-76fa-5f37-ab3d-2d9afc1ea2ce', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-ed9fa5d1212d451eb227d6c68e95acf3.jpg', 'dalat_heritage_002.jpg', 'image/jpeg', 372000,
  'Thung Lũng Tình Yêu', 'ManualCorrected', 'ocr-ev2-002', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('4211f121-90d4-532b-9d11-604e512f78b9', 'e2157542-76fa-5f37-ab3d-2d9afc1ea2ce', '50002', 1.0, '[290,380,440,460]', 'Manual')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '6f454150-3d85-58c8-89b2-f30f56f994e6', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-d96536ecad0d431597697756fb66b779.jpg', 'dalat_heritage_003.jpg', 'image/jpeg', 384000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-003', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('d0313079-0774-5d5e-825a-57739b7ec140', '6f454150-3d85-58c8-89b2-f30f56f994e6', '50003', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '53214de4-39e9-5810-8052-1210a19b8c04', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203017-3382baec195a4ff2a407aca5c54487c0.jpg', 'dalat_heritage_004.jpg', 'image/jpeg', 396000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-004', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('1945cd4f-f4aa-5afb-b074-5088902b598b', '53214de4-39e9-5810-8052-1210a19b8c04', '50004', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '451ca11c-bf74-5242-9407-7cb25ced283f', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203009-fe1d7304ce414ad4985d18d07b2cc840.jpg', 'dalat_heritage_005.jpg', 'image/jpeg', 408000,
  'Thung Lũng Tình Yêu', 'ManualCorrected', 'ocr-ev2-005', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('9d992376-b50b-5614-bdba-9d66bf554f36', '451ca11c-bf74-5242-9407-7cb25ced283f', '50005', 1.0, '[290,380,440,460]', 'Manual')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '99fa5f60-0c47-5754-9ebf-f72f5eb29cbc', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-af1ab98fddb94c5bad2f6bf1d01c3f5d.jpg', 'dalat_heritage_006.jpg', 'image/jpeg', 420000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-006', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('c92e9a3e-0fa7-5e6c-a27c-3ad3c99d260a', '99fa5f60-0c47-5754-9ebf-f72f5eb29cbc', '50006', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '16e4f3a6-34ce-5fd1-8808-7e9e6522f352', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-aba67d5e79c14ec6b4d7b62d861caf70.jpg', 'dalat_heritage_007.jpg', 'image/jpeg', 432000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-007', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('49cb9219-1640-53e3-a543-8d2d3313d328', '16e4f3a6-34ce-5fd1-8808-7e9e6522f352', '50007', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '9a95a530-36bb-54ab-ac80-e6b396d2ff86', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-05a83df3edc642e5865c3ad4d0e46fa6.jpg', 'dalat_heritage_008.jpg', 'image/jpeg', 444000,
  'Thung Lũng Tình Yêu', 'ManualCorrected', 'ocr-ev2-008', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('b3406229-9d49-51e6-bec2-bf14904f0713', '9a95a530-36bb-54ab-ac80-e6b396d2ff86', '50008', 1.0, '[290,380,440,460]', 'Manual')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'b180e915-3bdc-51b9-8051-4e126dda9a45', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-ed9fa5d1212d451eb227d6c68e95acf3.jpg', 'dalat_heritage_009.jpg', 'image/jpeg', 456000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-009', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('013bcc41-efcf-5e3f-b738-e24836fb857b', 'b180e915-3bdc-51b9-8051-4e126dda9a45', '100401', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '3b1faa0d-6043-54aa-aab2-ae792f447474', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-d96536ecad0d431597697756fb66b779.jpg', 'dalat_heritage_010.jpg', 'image/jpeg', 468000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-010', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('43ae4213-8c70-50ec-a9fd-c88751d9f95a', '3b1faa0d-6043-54aa-aab2-ae792f447474', '100402', 0.95, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '2f0aadc6-fb59-546c-afda-bea29f24626f', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203017-3382baec195a4ff2a407aca5c54487c0.jpg', 'dalat_heritage_011.jpg', 'image/jpeg', 480000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-011', false, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('fea8a53b-52f1-53c6-96bb-ca90f2f0ca1b', '2f0aadc6-fb59-546c-afda-bea29f24626f', '50001', 0.92, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'eefa2d28-2663-56a5-ac96-66446f43360d', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203009-fe1d7304ce414ad4985d18d07b2cc840.jpg', 'dalat_heritage_012.jpg', 'image/jpeg', 492000,
  'Thung Lũng Tình Yêu', 'Matched', 'ocr-ev2-012', false, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('44dceb44-5d77-5b9a-93d0-a00149dd8e7d', 'eefa2d28-2663-56a5-ac96-66446f43360d', '50002', 0.92, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  'b2523ebf-2bc6-555c-9eaf-17597d2c301d', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-af1ab98fddb94c5bad2f6bf1d01c3f5d.jpg', 'dalat_heritage_013.jpg', 'image/jpeg', 504000,
  'Thung Lũng Tình Yêu', 'NeedsReview', 'ocr-ev2-013', false, NULL,
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('e80057db-471b-51e3-a910-c32b73ba660a', 'b2523ebf-2bc6-555c-9eaf-17597d2c301d', '50003', 0.58, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photos (
  "Id","EventId","UploadedByUserId","Url","OriginalFileName","ContentType","SizeBytes","Zone",
  "Status","OcrJobId","IsPublished","PublishedAtUtc","CreatedAtUtc","UpdatedAtUtc"
) VALUES (
  '7073a347-d168-5590-bb09-c513639829a2', 'd2000002-0000-4000-8000-000000000002', 'a1555555-0001-4000-8000-000000000001', 'https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208182730-aba67d5e79c14ec6b4d7b62d861caf70.jpg', 'dalat_heritage_014.jpg', 'image/jpeg', 516000,
  'Thung Lũng Tình Yêu', 'RunnerReported', 'ocr-ev2-014', true, TIMESTAMPTZ '2026-11-30T09:10:00+00',
  TIMESTAMPTZ '2026-11-30T08:00:00+00', TIMESTAMPTZ '2026-11-30T08:06:00+00'
) ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_tags ("Id","PhotoId","BibNormalized","Confidence","BboxJson","Source")
VALUES ('2de8fd1b-de11-5aa4-aed9-c1fac73f8ebc', '7073a347-d168-5590-bb09-c513639829a2', '50004', 0.72, '[290,380,440,460]', 'Ocr')
ON CONFLICT ("Id") DO NOTHING;
INSERT INTO photo.photo_disputes (
  "Id","PhotoId","EventId","ReporterUserId","Reason","Kind","Status","ReviewerUserId","ReviewNote","CreatedAtUtc","ReviewedAtUtc"
) VALUES
(
  '784417ed-9c49-52ed-b04b-ae2a6ebfca1e', '7073a347-d168-5590-bb09-c513639829a2', 'd2000002-0000-4000-8000-000000000002', 'cccccccc-cccc-cccc-cccc-cccccccccccc',
  'Ảnh này nhận diện nhầm số BIB 50002, thực tế là VĐV khác mặc áo xanh.', 'WrongTag', 'Open',
  NULL, NULL, TIMESTAMPTZ '2026-12-01T08:00:00+00', NULL
),
(
  'bb57a0cd-2524-5eb7-8df0-76a6b94d3dfe', 'e2157542-76fa-5f37-ab3d-2d9afc1ea2ce', 'd2000002-0000-4000-8000-000000000002', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  'Nhờ cập nhật lại đúng số BIB 50001 giúp mình.', 'WrongTag', 'Approved',
  'a1555555-0001-4000-8000-000000000001', 'Đã sửa tag thủ công sang BIB 50001.', TIMESTAMPTZ '2026-11-30T10:00:00+00', TIMESTAMPTZ '2026-11-30T10:30:00+00'
) ON CONFLICT ("Id") DO NOTHING;

-- 11. RaceMonitoring (CheckpointScans, Logs, CutoffWarnings, OpsNotifications, SOS, Incidents)
INSERT INTO race_monitoring.race_event_logs (
  "Id","EventId","EventDistanceId","EventType","OccurredAtUtc","RecordedAtUtc","Metadata"
) VALUES
('0f94f6d8-0089-536b-b408-a087a55b1af7', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', 'RaceStarted', TIMESTAMPTZ '2026-12-08T23:00:00+00', TIMESTAMPTZ '2026-12-08T23:00:01+00', '{"distance":"10KM Competitive"}'::jsonb),
('6eb3d384-2a94-560e-a82c-117f4d376ea5', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000021', 'RaceStarted', TIMESTAMPTZ '2026-12-08T22:00:00+00', TIMESTAMPTZ '2026-12-08T22:00:01+00', '{"distance":"21KM Half Marathon"}'::jsonb)
ON CONFLICT DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('649eef58-7e1c-5481-9de8-74accf9168af', '2d403d26-929f-5920-bb0b-2115d16e9257', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('be04b4d5-02f1-5f6f-918a-2558b5355ce2', '2d403d26-929f-5920-bb0b-2115d16e9257', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', TIMESTAMPTZ '2026-12-08T23:00:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('8d2ff1ab-065c-58fd-bc35-95444c237e9c', '2d403d26-929f-5920-bb0b-2115d16e9257', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('5cc82d4d-ad7a-53e6-a3b1-42df07b343e3', '2d403d26-929f-5920-bb0b-2115d16e9257', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', TIMESTAMPTZ '2026-12-08T23:15:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('f124c95a-b3c0-5c5d-97e4-28d7d21befc6', '2d403d26-929f-5920-bb0b-2115d16e9257', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('a9c2cdb4-7433-5b48-9697-b819b41c3095', '2d403d26-929f-5920-bb0b-2115d16e9257', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', TIMESTAMPTZ '2026-12-08T23:30:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('b96de74c-a129-5078-95e5-15ce63cc6395', '1dd28a97-767a-5146-a9bc-1303ee977d85', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('76adb927-fead-5ae7-8a45-419ce1284f2d', '1dd28a97-767a-5146-a9bc-1303ee977d85', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', TIMESTAMPTZ '2026-12-08T23:00:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('8297fde8-4e12-59a1-a0d0-517a51cb1e1e', '1dd28a97-767a-5146-a9bc-1303ee977d85', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('dd4a60a4-8789-51e7-8eb1-cf6000481571', '1dd28a97-767a-5146-a9bc-1303ee977d85', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', TIMESTAMPTZ '2026-12-08T23:15:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('4eebb188-15fe-5109-a9a3-e9eadccafc3b', '1dd28a97-767a-5146-a9bc-1303ee977d85', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('98146949-301b-581b-85c5-8aea80461877', '1dd28a97-767a-5146-a9bc-1303ee977d85', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', TIMESTAMPTZ '2026-12-08T23:30:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('70f09402-6c5d-5aab-9924-45e0c6243cdc', 'dc928ffa-5251-561d-b7f1-050dac5bb095', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('3b4dd1fc-94ca-590b-8edb-43fcccddf287', 'dc928ffa-5251-561d-b7f1-050dac5bb095', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', TIMESTAMPTZ '2026-12-08T23:00:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('e0eb4e79-dbe5-57eb-9e30-2c9412ecbb64', 'dc928ffa-5251-561d-b7f1-050dac5bb095', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('15b3d904-da86-543b-bec3-bfcc803570f7', 'dc928ffa-5251-561d-b7f1-050dac5bb095', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', TIMESTAMPTZ '2026-12-08T23:15:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('34443268-5521-5e02-b05e-b2d776bcb8f2', 'dc928ffa-5251-561d-b7f1-050dac5bb095', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('613d5316-86d4-535a-a18a-8541ca83796d', 'dc928ffa-5251-561d-b7f1-050dac5bb095', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', TIMESTAMPTZ '2026-12-08T23:30:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('b475d293-a1ac-5b41-a185-724b98a197a2', '6c24d824-f553-57b9-8751-a2d091f4e9d8', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('4a4284f6-7860-520d-a0eb-d89f27347f26', '6c24d824-f553-57b9-8751-a2d091f4e9d8', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', TIMESTAMPTZ '2026-12-08T23:00:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('07dea831-f047-5d8c-986b-4b1f383c8270', '6c24d824-f553-57b9-8751-a2d091f4e9d8', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('c5220a75-c7fa-5379-b290-d90cb10f96f5', '6c24d824-f553-57b9-8751-a2d091f4e9d8', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', TIMESTAMPTZ '2026-12-08T23:15:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('eead6d43-367c-5c56-a2df-9382d624d1cc', '6c24d824-f553-57b9-8751-a2d091f4e9d8', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('b35edcc7-06eb-56e3-b7e3-c5f88aff8399', '6c24d824-f553-57b9-8751-a2d091f4e9d8', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', TIMESTAMPTZ '2026-12-08T23:30:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('27e3bd85-6c0d-5f76-b48d-f910d3992c8b', 'ff479255-1b62-5718-8e9e-4c955e840e4c', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('d543b089-08fa-59de-8e2a-9a572f7fd421', 'ff479255-1b62-5718-8e9e-4c955e840e4c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '48e1be8e-71f8-5b1d-bcab-e0170965c9f1', TIMESTAMPTZ '2026-12-08T23:00:30+00', TIMESTAMPTZ '2026-12-08T23:00:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('dfa853ee-851a-5abf-ae67-0d402f1198ee', 'ff479255-1b62-5718-8e9e-4c955e840e4c', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('8ce0a3f2-e93d-5a4e-9859-903ebb5b7f7b', 'ff479255-1b62-5718-8e9e-4c955e840e4c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '4717d387-e3ac-594a-b8ee-e3327738ae94', TIMESTAMPTZ '2026-12-08T23:15:30+00', TIMESTAMPTZ '2026-12-08T23:15:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('139195f8-ac9e-5d58-8080-00e9f729d8a8', 'ff479255-1b62-5718-8e9e-4c955e840e4c', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('7d748a96-29a9-5ea7-a37d-6e9b784037df', 'ff479255-1b62-5718-8e9e-4c955e840e4c', 'd1000001-0000-4000-8000-000000000001', 'd1000001-0001-4000-8000-000000000010', '1944cc85-7c10-5156-badc-1efbf71d4313', TIMESTAMPTZ '2026-12-08T23:30:30+00', TIMESTAMPTZ '2026-12-08T23:30:30+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('33aed60a-cfe4-5eab-8385-741b5e915fea', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('87fb576e-0417-5b4f-aa2a-3ad69fccf667', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('a812a4b6-ee5e-553b-90a7-0208ea7144cd', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('fbd608f3-3336-59ab-a687-4f0c9e1fed5c', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('490a1577-46b2-572e-bee5-3b03a19ec2f8', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('05accc2c-cc21-5eaf-80f2-33485fb2f213', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('98b86d42-a475-566e-9a8a-88b0ade7ead8', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('c61e96f3-6ddf-5896-bb31-c95176d23be3', '41e13913-aa2b-5f13-81f1-5a05acee1d0a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('86c83bbf-7b40-5c38-990a-3b8ec0e44e45', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('23c82de9-528e-586f-8906-49786b6f6a98', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('1ca86297-c65a-50a1-83b3-a3cba6807142', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('587320e0-6333-5691-9001-fab5306f9e6e', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('5a2e6533-ce39-5c21-98f9-91437e8c1d19', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('e260583a-6fb7-5a3a-8c91-6b2b6d2175c3', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('a6daab93-c46e-53d8-bd9f-36669986efd3', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('fca0bfa7-b310-529f-b2c1-ab340aa5b675', '30a84b4c-5206-5e33-b1c8-bf5175e0c575', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('b21dfd30-9d3f-5498-8ca6-a0e49db17e54', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('18c58a52-8141-5184-b95e-99ae91a0880a', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('d6fa2880-6dcf-5e98-aa05-abe5e25130a4', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('58b5c091-34ae-5aad-9715-fac7273b6b56', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('2faf3d48-7c25-5111-bab2-fa3d093f590b', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('a4076130-ace4-57ab-b71b-80cfc1fc6ac9', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('c5773945-2f03-5152-b81f-61e7d615aafb', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('48d123a0-1406-55a1-87d1-1cd828694957', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('343e270a-1181-5ad8-9557-31208ecce902', 'efa30cde-3420-5f61-aed9-7f73bafede9f', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('f7ac5673-5ff0-5c4c-9fba-2c35a9effbaf', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('fd7b975e-a064-50a2-97e5-55906848efe4', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('98ec62c8-723a-5957-9748-41a85b4d213d', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('7633f3f1-0901-5e24-b1e3-58e0ad902bca', 'efa30cde-3420-5f61-aed9-7f73bafede9f', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('3afaa175-616f-5629-bd64-f68249c0708a', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('96d4fe9d-60cb-55fa-a921-5385313c9edc', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('0957f478-c086-5e9f-b53d-5786cd4229de', 'efa30cde-3420-5f61-aed9-7f73bafede9f', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('8ce888a7-71e4-56ef-974b-a8de3204633a', '11b25965-e2f1-555f-9264-86497eca39a5', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('b9e41108-1d09-5587-bd69-93f6926fb29c', '11b25965-e2f1-555f-9264-86497eca39a5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('69559907-3180-5315-ab5b-7c2793f0075f', '11b25965-e2f1-555f-9264-86497eca39a5', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('83c603e7-39ae-5e8f-bf86-d77622c20385', '11b25965-e2f1-555f-9264-86497eca39a5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('90b9c3bf-c3b8-5502-b15f-a03408772254', '11b25965-e2f1-555f-9264-86497eca39a5', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('39a59e28-3696-533f-a6b3-fb392032970c', '11b25965-e2f1-555f-9264-86497eca39a5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('bca08593-5c7b-5ba0-a47c-f9eea50390a3', '11b25965-e2f1-555f-9264-86497eca39a5', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('d19ca99c-dff1-55ad-9ea5-64d84e6fad96', '11b25965-e2f1-555f-9264-86497eca39a5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('850c5d93-187c-56c2-983c-b7295db47b7c', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('80587f9b-c3b0-5e64-964a-dab04903a13b', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('b6085f76-cab6-52b7-8e63-cc57b5adcbfc', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('f2fb69f3-c6c5-5771-a164-fa396b5c3bba', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('56874183-575f-575c-a881-316cc3cb6031', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('fd99a456-c66d-5f9a-a1ce-678d34970780', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('0e5373c0-0c98-5fe6-9fc6-1bcd585efb73', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('9023d31b-c6b0-5699-b9ce-981fb0147d6a', 'fd2d2161-17d8-5dc5-8961-a7119baeb4ab', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('bc251ef4-0d41-5b57-af36-1cf8d784eb99', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('98d93b16-3d43-5369-9681-d44e527c1abd', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('8fdc11d7-995f-54a7-8cb5-1940916fcc76', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('eca02448-4ca9-5936-aa56-168f3e15a6eb', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('0bcb3048-9c49-524a-8dd4-a4633760a711', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('def48055-1485-5164-946e-8b4f4f84b0a2', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('a9776ffc-2e4e-50fa-9672-c6387e641a92', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('abf00d34-da6d-5d74-b488-4382aeb6cff2', 'c31871ae-ab1f-587d-b029-dc3268c29cc5', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('737eeefe-da78-51cc-a923-c86502b7e356', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('fd3f6dbc-d4c8-5f8b-9ddb-352356d40413', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '14306260-b1f7-5c5e-bd51-3bb2b9192c5d', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('54f8e2b2-1fec-5c27-8385-41473943ce56', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('9945bb6b-eaca-5b96-934a-334383673e8c', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'e8e96cb4-127c-5ecb-b9ae-e5e582f29735', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('32259352-a536-52cc-a873-6b1fb70fafff', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('9a730538-203b-5f7b-a9dd-e395a7fffbb0', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', '8e86a8d6-f840-5770-a822-e0e3ef0191b4', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('e4ab8106-2960-51d8-a9e8-da4d6ae02cec', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('053c2181-d20a-50e6-a0e0-e56c1546b868', 'cb8fb725-8780-5e1a-8778-ec498d0dbb9a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'f8f3272b-a7ae-575f-b7f3-ed9ecae826f0', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('d353908f-2da1-5ee7-a076-cd113474f052', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('153ba869-6fc1-51b5-a628-3206ceb78771', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('a437524e-fc8e-57ec-86b8-82f35953263a', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('b477b74d-ec20-5fd9-a483-c7664bf1113a', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('605054bd-bd4b-59a8-b011-2d5736b8fea7', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('3a969c7b-f934-59ba-aaf9-785c664d7714', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('eb17ea23-0bd6-5e12-979e-b01dfcfd6f46', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('695e836e-a940-5ec4-b498-80fb4770315d', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('62d36d06-bdc9-53d9-8561-6dd84d13be95', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('b0d34562-8aee-5258-b95d-dfb351f60ca5', '4d06ddf9-c6b1-5ccb-84ff-68bea762ac8a', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', TIMESTAMPTZ '2026-11-28T23:40:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('04a19eaf-5b9c-5211-9281-6f961dc7e854', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('e295b33b-7857-5bc3-9efb-2e738f852191', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('366e4f0c-3da4-5d4d-8a4d-9f87b5fea7cd', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('ea5fce23-fce0-51f4-a53a-16b5a67a48b6', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('026ba0c4-e232-5027-8f3a-c60850549f63', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('fca0ba2b-de8b-565d-a469-85043400bc9f', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('e27d0fb0-95ea-567a-a8d4-2758317cf344', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('c058093d-6147-5918-b5cb-d5149a9904af', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('755a938e-d6d8-5f5c-832e-39aaaa1d380b', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('b0589bce-b8ea-5462-af1c-679ebda6102b', '2a2eb5f1-bb7c-553f-b73a-897e85daf013', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', TIMESTAMPTZ '2026-11-28T23:40:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('09ae09dc-def0-5d0f-ba06-f6f7ac04efc3', 'f230ff01-4d78-5913-9735-5e4404462df7', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('1e0e88d3-c13d-5a58-9e3f-870c6088a8af', 'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('3a3962cf-6756-5ae3-ac84-64a68c7415c8', 'f230ff01-4d78-5913-9735-5e4404462df7', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('82d0a06a-4163-5ac3-9961-c4c6029f958d', 'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('f271237e-d1e3-5dbb-8c32-0f62f7b5b6ba', 'f230ff01-4d78-5913-9735-5e4404462df7', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('d9b053cf-59a1-547f-b3f4-992176764af6', 'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('6df994ce-c313-5aec-8ea7-11b6836242c7', 'f230ff01-4d78-5913-9735-5e4404462df7', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('5249e0d3-7956-5e35-81b6-f92c8ba27383', 'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('4a2ad79c-68f4-551f-9b23-c86d94bd3cdf', 'f230ff01-4d78-5913-9735-5e4404462df7', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('0b69e821-06c4-5011-a255-76585d4380fe', 'f230ff01-4d78-5913-9735-5e4404462df7', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', TIMESTAMPTZ '2026-11-28T23:40:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('8632051f-dc5c-5533-8cdb-8de345d80ce2', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('53150428-a5e2-5802-85c9-17500709dcbd', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'b1609528-1d84-54dd-af20-38e9325f24aa', TIMESTAMPTZ '2026-11-28T23:00:00+00', TIMESTAMPTZ '2026-11-28T23:00:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('cd2b1199-8648-58fd-8b61-41eed1ed2d84', '21ffc55e-d879-5f2e-bda8-c7119c71b896', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('075da396-58f7-51f4-ba35-7647a00710df', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '39c09932-580a-5754-a82d-7f192ced4222', TIMESTAMPTZ '2026-11-28T23:10:00+00', TIMESTAMPTZ '2026-11-28T23:10:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('0c1defd2-9736-59a6-9ea4-b5b3d143bbc1', '21ffc55e-d879-5f2e-bda8-c7119c71b896', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('e85941dc-5c9e-57e8-abca-cfcba3663784', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '69b5a49b-4332-534a-a0de-ecfe8c209c3c', TIMESTAMPTZ '2026-11-28T23:20:00+00', TIMESTAMPTZ '2026-11-28T23:20:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('4e74dd32-b748-5386-acae-6891710e6084', '21ffc55e-d879-5f2e-bda8-c7119c71b896', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('a7c79c95-8254-5b31-b7ce-60ef134f4a3f', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '0a5952e5-ee94-583b-b1f9-e8513da38f6f', TIMESTAMPTZ '2026-11-28T23:30:00+00', TIMESTAMPTZ '2026-11-28T23:30:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.checkpoint_scans ("Id","RegistrationId","CheckpointId","ScannedAtUtc","ScanMethod")
VALUES ('da298aa4-1560-5308-94b3-01fe662d4bbb', '21ffc55e-d879-5f2e-bda8-c7119c71b896', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', 'RFID') ON CONFLICT ("Id") DO NOTHING;
INSERT INTO event.event_registration_checkpoint_passages ("Id","RegistrationId","EventId","DistanceId","CheckpointId","PassedAtUtc","CreatedAtUtc")
VALUES ('c9215604-11ab-5174-87ac-10bc471537fd', '21ffc55e-d879-5f2e-bda8-c7119c71b896', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', '9c377f32-8445-5d4e-b6ff-4fb5e6650276', TIMESTAMPTZ '2026-11-28T23:40:00+00', TIMESTAMPTZ '2026-11-28T23:40:00+00') ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;
INSERT INTO race_monitoring.cutoff_warnings (
  "Id","EventId","EventName","DistanceId","DistanceName","RegistrationId","BibNumber","RunnerName",
  "CheckpointId","CheckpointName","CheckpointKm","CheckpointSortOrder","CutoffAtUtc","DetectedAtUtc",
  "LastCheckpointId","LastCheckpointName","LastPassedAtUtc","Status"
) VALUES (
  '32e839fc-c009-5f56-88aa-bf2f1e855c9d', 'd1000001-0000-4000-8000-000000000001', 'RaceDay Sài Gòn Riverside Marathon 2026', 'd1000001-0001-4000-8000-000000000010', '10KM Competitive',
  '62c99cac-6797-511c-bd2d-10f018887b70', '100410', 'Bùi Phương Anh',
  '1944cc85-7c10-5156-badc-1efbf71d4313', 'Checkpoint 5km', 5.0, 3,
  TIMESTAMPTZ '2026-12-09T01:30:00+00', TIMESTAMPTZ '2026-12-09T01:35:00+00',
  '4717d387-e3ac-594a-b8ee-e3327738ae94', 'Trạm tiếp nước 2.5km', TIMESTAMPTZ '2026-12-08T23:40:00+00', 'Active'
) ON CONFLICT ("RegistrationId", "CheckpointId") DO NOTHING;

INSERT INTO race_monitoring.ops_notifications (
  "Id","EventId","EventName","Type","RegistrationId","BibNumber","RunnerName","DistanceName","Detail","OccurredAtUtc","CreatedAtUtc"
) VALUES
(
  '68546d9e-c865-5803-a60f-83f31f7be69c', 'd1000001-0000-4000-8000-000000000001', 'RaceDay Sài Gòn Riverside Marathon 2026', 'BroomArrived',
  NULL, NULL, NULL, '10KM Competitive', 'Xe chốt đoàn đã qua Trạm tiếp nước km 2.5 — đường chạy thông thoáng',
  TIMESTAMPTZ '2026-12-09T01:10:00+00', TIMESTAMPTZ '2026-12-09T01:10:00+00'
),
(
  '9c138f02-09da-5e23-950e-9ad99cf4ac94', 'd2000002-0000-4000-8000-000000000002', 'RaceDay Đà Lạt Heritage Marathon 2026', 'RunnerDns',
  '881b8df2-139a-5c3c-92f4-e7d7ff159895', '210909', 'Lý Công Hậu', '21KM Half Marathon', 'VĐV không qua vạch xuất phát trong thời gian quy định',
  TIMESTAMPTZ '2026-11-28T22:45:00+00', TIMESTAMPTZ '2026-11-28T22:45:00+00'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO race_monitoring.staff_incidents (
  "Id","EventId","UserId","Kind","StaffName","Role","ZoneName","IncidentType","Description","Latitude","Longitude","AccuracyMeters","OccurredAtUtc","DistanceId"
) VALUES (
  'd10467fd-e056-5dad-918f-3bd9584d2ee5', 'd1000001-0000-4000-8000-000000000001', 'a1444444-0002-4000-8000-000000000002', 'Report', 'Trần Điều Phối Hai', 'race-staff',
  '5KM Sunset Run — Trạm tiếp nước', 'Logistics', 'Đã bổ sung thêm 10 thùng nước mát tại trạm giữa đường',
  10.85878, 106.78895, 12.0, TIMESTAMPTZ '2026-12-09T01:20:00+00', 'd1000001-0001-4000-8000-000000000005'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO device.linked_devices ("Id","RunnerUserId","ClientDeviceId","Name","LinkedAtUtc")
VALUES ('837fa1e4-2f0f-57d6-8e3b-656f80bbfc2d', 'f1111111-0027-4000-8000-000000000027', 'garmin-forerunner-965-demo', 'Garmin Forerunner 965', TIMESTAMPTZ '2026-12-01T00:00:00+00')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO device.sos_alerts ("Id","RunnerUserId","LinkedDeviceId","EventId","Status","CreatedAtUtc")
VALUES ('eb6cfd73-473e-53cd-b3cd-d3bb6b8e9b8a', 'f1111111-0027-4000-8000-000000000027', '837fa1e4-2f0f-57d6-8e3b-656f80bbfc2d', 'd1000001-0000-4000-8000-000000000001', 'Open', TIMESTAMPTZ '2026-12-09T01:40:00+00')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO device.sos_locations ("Id","SosAlertId","Lat","Lng","Accuracy","Battery","RecordedAtUtc","ReceivedAtUtc")
VALUES ('ec2fef53-be81-52d2-ac63-493b8ffb35c5', 'eb6cfd73-473e-53cd-b3cd-d3bb6b8e9b8a', 10.85171, 106.77707, 8.5, 74, TIMESTAMPTZ '2026-12-09T01:40:00+00', TIMESTAMPTZ '2026-12-09T01:40:02+00')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO race_monitoring.emergency_resources ("Id","EventId","ResourceCode","ResourceType","Name","Status","Notes") VALUES
('0b210fdb-2ccc-5468-9e8c-9d11bf6a1f83', 'd1000001-0000-4000-8000-000000000001', 'MED-01', 'MedicalTeam', 'Tổ y tế Thủ Thiêm 1', 'Available', 'Sẵn sàng cơ động xe điện'),
('6a4e5101-88ff-530c-bb7c-0e3995ad8c72', 'd1000001-0000-4000-8000-000000000001', 'AMB-01', 'Ambulance', 'Xe cứu thương 115 trực chiến', 'Available', 'Đậu tại khu vực Vạch đích')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO race_monitoring.emergency_responses ("Id","SourceSosAlertId","IncidentType","Priority","Status")
VALUES ('f517e491-1b5c-5434-b41b-b2eb82aec630', 'eb6cfd73-473e-53cd-b3cd-d3bb6b8e9b8a', 'Heat', 'High', 'Open')
ON CONFLICT ("SourceSosAlertId") DO NOTHING;

-- 12. Event Complaints (Runner & RaceStaff) & Manager Event Reports on Event 2
INSERT INTO event.event_complaints (
  "Id","EventId","DistanceId","UserId","Title","Content","EvidenceLinksJson","ResponseContent","Status",
  "CreatedAtUtc","RepliedAtUtc","RepliedByUserId","Source","BibNumber","Category"
) VALUES
(
  '890dd572-0e72-52fd-9b7a-ba0b8439afeb', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'cccccccc-cccc-cccc-cccc-cccccccccccc',
  'Kiểm tra lại thành tích chip time tại vạch đích 5KM',
  'Đồng hồ cá nhân của tôi ghi nhận 23:12 nhưng bảng hiển thị 23:15, nhờ BTC kiểm tra giúp.',
  '["https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-05a83df3edc642e5865c3ad4d0e46fa6.jpg"]'::jsonb,
  NULL, 'Pending',
  TIMESTAMPTZ '2026-12-01T08:30:00+00', NULL, NULL, 'Runner', '50002', 'ResultTime'
),
(
  'd6bb04b9-b8c9-5449-b9c1-6b8c3c09ef5c', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000010', 'a1444444-0001-4000-8000-000000000001',
  'Báo cáo sai số giờ quét RFID tại trạm km 5.0',
  'Tình nguyện viên quét bổ sung bằng app cho BIB 100405 lúc 06:48 sau khi thảm đọc chậm 5 giây.',
  '[]'::jsonb,
  'BTC đã đối chiếu log thảm và cập nhật thành tích chính xác cho VĐV.', 'Accepted',
  TIMESTAMPTZ '2026-11-29T10:00:00+00', TIMESTAMPTZ '2026-11-30T06:00:00+00', 'dddddddd-dddd-dddd-dddd-dddddddddddd', 'RaceStaff', '100405', 'ResultTime'
),
(
  '7a470bd2-4408-501d-9006-c32b3e407305', 'd2000002-0000-4000-8000-000000000002', 'd2000002-0002-4000-8000-000000000005', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  'Ảnh BIB 50001 bị mờ ở góc chụp',
  'Xin BTC hỗ trợ kiểm tra xem có ảnh gốc rõ hơn ở vạch đích không.',
  '["https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-photos/b8fdd6c9c6a644d99958a98c8094fba8/20261208203018-ed9fa5d1212d451eb227d6c68e95acf3.jpg"]'::jsonb,
  NULL, 'Pending',
  TIMESTAMPTZ '2026-12-01T09:00:00+00', NULL, NULL, 'Runner', '50001', 'Photo'
) ON CONFLICT ("Id") DO NOTHING;

INSERT INTO event.event_reports (
  "Id","EventId","ReporterUserId","RegistrationId","ReporterName","ReporterEmail",
  "Category","Title","Content","EvidenceLinksJson","Status","CreatedAtUtc"
) VALUES (
  '9fe973d4-a7f5-57e0-8c2d-2577500a9c33', 'd2000002-0000-4000-8000-000000000002', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', '0ba98da3-4fbc-54a7-a59f-7f27dc28578b',
  'Phạm Minh Dũng', 'dung.pham@raceday.vn',
  'Organization', 'Phản ánh thiếu nước mát tại km 8 lúc nắng lên',
  'Nhờ Manager lưu ý BTC bổ sung thêm đá lạnh cho các giải sau.',
  '[]'::jsonb, 'Open', TIMESTAMPTZ '2026-12-01T11:00:00+00'
) ON CONFLICT ("Id") DO NOTHING;

COMMIT;

-- Summary check
SELECT 'events_seeded' AS metric, count(*)::text AS val FROM event.race_events WHERE "Id" IN ('d1000001-0000-4000-8000-000000000001','d2000002-0000-4000-8000-000000000002','d3000003-0000-4000-8000-000000000003','d4000004-0000-4000-8000-000000000004','d5000005-0000-4000-8000-000000000005')
UNION ALL SELECT 'runners_total', count(*)::text FROM iam.users WHERE role_id = '22222222-2222-2222-2222-222222222222'
UNION ALL SELECT 'ev1_paid_regs', count(*)::text FROM event.event_registrations WHERE "EventId" = 'd1000001-0000-4000-8000-000000000001' AND "Status" IN ('Confirmed','Finished','PendingApproval')
UNION ALL SELECT 'ev2_paid_regs', count(*)::text FROM event.event_registrations WHERE "EventId" = 'd2000002-0000-4000-8000-000000000002' AND "Status" IN ('Confirmed','Finished')
UNION ALL SELECT 'map_courses', count(*)::text FROM map.race_courses WHERE "EventId" IN ('d1000001-0000-4000-8000-000000000001','d2000002-0000-4000-8000-000000000002','d3000003-0000-4000-8000-000000000003','d4000004-0000-4000-8000-000000000004','d5000005-0000-4000-8000-000000000005')
UNION ALL SELECT 'photos_total', count(*)::text FROM photo.photos WHERE "EventId" IN ('d1000001-0000-4000-8000-000000000001','d2000002-0000-4000-8000-000000000002')
UNION ALL SELECT 'prizes_awards_ev2', count(*)::text FROM event.event_prize_awards WHERE "EventId" = 'd2000002-0000-4000-8000-000000000002';