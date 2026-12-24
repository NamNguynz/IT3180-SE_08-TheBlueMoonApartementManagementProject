-- =============================================================================
-- BlueMoon Residence: xóa dữ liệu nghiệp vụ cũ và nạp bộ dữ liệu mới
--   1 tòa nhà duy nhất "Tòa A", 200 căn hộ, 180 hộ khẩu, ~450 nhân khẩu,
--   các khoản thu sinh hoạt thực tế (phí quản lý, bảo trì, gửi xe, thu hộ điện nước...).
-- Chạy: psql -v ON_ERROR_STOP=1 -f scripts/reset-demo-data.sql
--       hoặc dán vào SQL Editor (Supabase / pgAdmin).
--
-- GIỮ LẠI: users, user_roles (tài khoản đăng nhập), audit_logs (nhật ký bất biến)
-- và data_protection_keys (khóa cookie/antiforgery - xóa thì mọi người bị đăng xuất).
-- =============================================================================

BEGIN;

-- 1) Xóa dữ liệu nghiệp vụ cũ. CASCADE dọn luôn các bảng con tham chiếu.
TRUNCATE TABLE
    apartment_ownerships,
    apartments,
    ballots,
    bank_transactions,
    billing_period_item_tiers,
    billing_period_item_type_rates,
    billing_period_items,
    billing_periods,
    buildings,
    complaints,
    contribution_campaigns,
    contributions,
    debt_reminders,
    facility_items,
    fee_apartment_rates,
    fee_items,
    fee_notices,
    fee_rates,
    fee_tier_rates,
    fee_type_rates,
    households,
    maintenance_expenses,
    facility_maintenance_histories,
    notification_reads,
    notifications,
    parking_slots,
    parking_zones,
    payment_intents,
    payments,
    receivables,
    resident_changes,
    resident_claims,
    residents,
    service_providers,
    utility_usages,
    vehicle_types,
    vehicles,
    vote_campaigns,
    vote_options
RESTART IDENTITY CASCADE;

-- 2) Một tòa nhà duy nhất.
INSERT INTO buildings ("Name", "CreatedAt")
VALUES ('Tòa A', now());

-- 3) 200 căn hộ: 20 tầng x 10 căn/tầng, mã A-0101 ... A-2010.
INSERT INTO apartments ("Code", "BuildingId", "Type", "Floor", "Area", "BedroomCount", "Status", "Notes")
SELECT
    'A-' || lpad(f.floor::text, 2, '0') || lpad(f.unit::text, 2, '0'),
    (SELECT "Id" FROM buildings LIMIT 1),
    CASE
        WHEN f.floor = 20 AND f.unit >= 9 THEN 'Penthouse'
        WHEN f.floor = 1 AND f.unit = 1 THEN 'Kiot'
        ELSE 'CanHo'
    END,
    f.floor,
    CASE
        WHEN f.unit <= 2 THEN 42 + (f.floor % 4)        -- studio 42-45 m²
        WHEN f.unit <= 5 THEN 56 + (f.floor % 6)        -- 1 phòng ngủ 56-61 m²
        WHEN f.unit <= 8 THEN 72 + (f.floor % 7)        -- 2 phòng ngủ 72-78 m²
        WHEN f.unit = 9 THEN 96 + (f.floor % 5)         -- 3 phòng ngủ 96-100 m²
        ELSE 118 + (f.floor % 6)                        -- 4 phòng ngủ / penthouse 118-123 m²
    END,
    CASE
        WHEN f.unit <= 2 THEN 0
        WHEN f.unit <= 5 THEN 1
        WHEN f.unit <= 8 THEN 2
        WHEN f.unit = 9 THEN 3
        ELSE 4
    END,
    CASE
        WHEN f.floor % 9 = 0 THEN 'DangSuaChua'
        WHEN (f.floor + f.unit) % 3 = 0 THEN 'DangChoThue'
        ELSE 'DaChoThue'
    END,
    CASE
        WHEN f.floor = 1 AND f.unit = 1 THEN 'Mặt tiền, văn phòng ban quản trị'
        WHEN f.unit = 10 THEN 'Căn góc, ban công kép'
        WHEN f.floor = 20 THEN 'Tầng cao nhất'
        ELSE NULL
    END
FROM (SELECT g, ((g - 1) / 10) + 1 AS floor, ((g - 1) % 10) + 1 AS unit
      FROM generate_series(1, 200) AS g) AS f;

-- 4) 180 hộ khẩu (mỗi căn tối đa một hộ; 20 căn đang để trống cho thuê).
--    Tên chủ hộ sinh theo công thức cố định để bước sau dùng lại đúng tên đó.
WITH pool AS (
    SELECT
        ARRAY['Nguyễn','Trần','Lê','Phạm','Hoàng','Huỳnh','Phan','Vũ','Võ','Đặng','Bùi','Đỗ','Hồ','Ngô','Dương','Lý']::text[] AS ho,
        ARRAY['Hùng','Dũng','Tuấn','Nam','Khánh','Long','Sơn','Hải','Phong','Trung','Kiên','Thắng','Toàn','Hiếu','Anh']::text[] AS ten_nam,
        ARRAY['Mai','Hương','Lan','Hà','Linh','Ngọc','Yến','Nhung','Trang','Thảo','Hằng','Phương','Tâm','Ly','Nga']::text[] AS ten_nu
),
numbered AS (
    SELECT a."Id", a."Code", row_number() OVER (ORDER BY a."Code")::int AS n
    FROM apartments a
)
INSERT INTO households ("ApartmentId", "HouseholdNumber", "HeadName", "HouseNumber", "RegisteredAt")
SELECT
    x."Id",
    'HK-' || x."Code",
    CASE WHEN x.n % 5 = 0
         THEN p.ho[(x.n % 16) + 1] || ' Thị ' || p.ten_nu[(x.n * 7) % 15 + 1]
         ELSE p.ho[(x.n % 16) + 1] || ' Văn ' || p.ten_nam[(x.n * 7) % 15 + 1]
    END,
    x."Code",
    timestamptz '2019-05-20 00:00:00+07' + (x.n * 9 || ' days')::interval
FROM numbered x
CROSS JOIN pool p
WHERE x.n % 10 <> 0
ORDER BY x.n;

-- 5) Nhân khẩu: mỗi hộ 1-4 người (chủ hộ, vợ/chồng, con, có hộ thêm cha mẹ).
WITH h AS (
    SELECT "Id", "HeadName", row_number() OVER (ORDER BY "HouseholdNumber")::int AS n
    FROM households
),
pool AS (
    SELECT
        ARRAY['Nguyễn','Trần','Lê','Phạm','Hoàng','Huỳnh','Phan','Vũ','Võ','Đặng','Bùi','Đỗ','Hồ','Ngô','Dương','Lý']::text[] AS ho,
        ARRAY['Hùng','Dũng','Tuấn','Nam','Khánh','Long','Sơn','Hải','Phong','Trung','Kiên','Thắng','Toàn','Hiếu','Anh']::text[] AS ten_nam,
        ARRAY['Mai','Hương','Lan','Hà','Linh','Ngọc','Yến','Nhung','Trang','Thảo','Hằng','Phương','Tâm','Ly','Nga']::text[] AS ten_nu,
        ARRAY['Minh','Gia','Đức','Quang']::text[] AS dem_con_nam,
        ARRAY['Ngọc','Gia','Thu','Khánh']::text[] AS dem_con_nu
),
members AS (
    SELECT h."Id" AS household_id, h."HeadName", h.n, g AS member_no
    FROM h
    CROSS JOIN LATERAL generate_series(1, 1 + (h.n % 4)) AS g
)
INSERT INTO residents ("HouseholdId", "FullName", "DateOfBirth", "Gender", "ResidenceStatus", "Relationship")
SELECT
    m.household_id,
    CASE
        WHEN m.member_no = 1 THEN m."HeadName"
        WHEN m.member_no = 2 THEN
            p.ho[((m.n * 3 + 4) % 16) + 1] ||
            CASE WHEN m.n % 5 = 0 THEN ' Văn ' ELSE ' Thị ' END ||
            CASE WHEN m.n % 5 = 0 THEN p.ten_nam[(m.n * 5) % 15 + 1] ELSE p.ten_nu[(m.n * 5) % 15 + 1] END
        ELSE
            p.ho[((m.n * 7 + m.member_no * 3) % 16) + 1] || ' ' ||
            CASE WHEN (m.n + m.member_no) % 2 = 0
                 THEN p.dem_con_nu[(m.n + m.member_no) % 4 + 1] || ' ' || p.ten_nu[((m.n + m.member_no) * 3) % 15 + 1]
                 ELSE p.dem_con_nam[(m.n + m.member_no) % 4 + 1] || ' ' || p.ten_nam[((m.n + m.member_no) * 3) % 15 + 1]
            END
    END,
    (CASE
        WHEN m.member_no = 1 THEN make_date(1962 + (m.n % 30), (m.n % 12) + 1, (m.n % 27) + 1)
        WHEN m.member_no = 2 THEN make_date(1965 + (m.n % 28), ((m.n + 3) % 12) + 1, ((m.n + 5) % 27) + 1)
        WHEN m.member_no = 3 THEN make_date(1996 + (m.n % 24), ((m.n + 1) % 12) + 1, ((m.n + 7) % 27) + 1)
        WHEN m.n % 7 = 0 THEN make_date(1935 + (m.n % 20), ((m.n + 2) % 12) + 1, ((m.n + 4) % 27) + 1)
        ELSE make_date(2002 + (m.n % 17), ((m.n + 6) % 12) + 1, ((m.n + 8) % 27) + 1)
    END)::timestamptz,
    CASE
        WHEN m.member_no = 1 THEN CASE WHEN m.n % 5 = 0 THEN 'Nữ' ELSE 'Nam' END
        WHEN m.member_no = 2 THEN CASE WHEN m.n % 5 = 0 THEN 'Nam' ELSE 'Nữ' END
        ELSE CASE WHEN (m.n + m.member_no) % 2 = 0 THEN 'Nữ' ELSE 'Nam' END
    END,
    CASE
        WHEN m.member_no = 2 AND m.n % 17 = 0 THEN 'TamVang'
        WHEN m.member_no = 3 AND m.n % 13 = 0 THEN 'TamTru'
        WHEN m.member_no = 4 AND m.n % 19 = 0 THEN 'DaChuyenDi'
        ELSE 'ThuongTru'
    END,
    CASE
        WHEN m.member_no = 1 THEN 'ChuHo'
        WHEN m.member_no = 2 THEN 'VoChong'
        WHEN m.member_no = 4 AND m.n % 7 = 0 THEN 'ChaMe'
        ELSE 'Con'
    END
FROM members m
CROSS JOIN pool p;

-- 6) Quyền sở hữu: chủ hộ đứng tên căn hộ mình đang ở (chỉ chạy khi đã có tài khoản).
INSERT INTO apartment_ownerships
    ("ApartmentId", "ResidentId", "Role", "FromDate", "ToDate", "CreatedById", "CreatedAt")
SELECT h."ApartmentId", r."Id", 'ChuSoHuu', DATE '2018-01-01', NULL, u."Id", now()
FROM households h
JOIN residents r ON r."HouseholdId" = h."Id" AND r."Relationship" = 'ChuHo'
CROSS JOIN LATERAL (SELECT "Id" FROM users ORDER BY "Id" LIMIT 1) AS u;

-- 7) Loại xe, nhà cung cấp và các khoản thu sinh hoạt thực tế tại chung cư.
INSERT INTO vehicle_types ("Name", "RequiresPlate", "IsActive")
VALUES ('Xe máy', true, true), ('Ô tô', true, true);

INSERT INTO service_providers ("Name", "ServiceType", "Phone", "Unit", "IsActive", "CreatedAt")
VALUES
    ('Công ty Điện lực TP.HCM (EVN HCMC)', 'Dien', '19001009', 'kWh', true, now()),
    ('Công ty Cấp nước TP.HCM (SAWACO)',   'Nuoc', '19002325', 'm³',  true, now()),
    ('FPT Telecom',                        'Internet', '19006600', 'gói', true, now());

INSERT INTO fee_items
    ("Code", "Name", "FeeType", "FeeScope", "FeeCycle", "CalculationBasis",
     "VehicleTypeId", "ServiceProviderId", "BuildingId", "Unit", "Note",
     "EffectiveFrom", "EffectiveTo", "CreatedById", "CreatedAt", "RateMode")
SELECT
    v."Code", v."Name", v."FeeType", v."FeeScope", v."FeeCycle", v."CalculationBasis",
    CASE WHEN v."Code" = 'GX-XM' THEN (SELECT "Id" FROM vehicle_types WHERE "Name" = 'Xe máy')
         WHEN v."Code" = 'GX-OT' THEN (SELECT "Id" FROM vehicle_types WHERE "Name" = 'Ô tô')
         ELSE NULL END,
    CASE WHEN v."Code" = 'DIEN-EVN'    THEN (SELECT "Id" FROM service_providers WHERE "ServiceType" = 'Dien')
         WHEN v."Code" = 'NUOC-SAWACO' THEN (SELECT "Id" FROM service_providers WHERE "ServiceType" = 'Nuoc')
         ELSE NULL END,
    CASE WHEN v."Code" = 'BT-01' THEN (SELECT "Id" FROM buildings LIMIT 1) ELSE NULL END,
    v."Unit", v."Note", v."EffectiveFrom", NULL, u."Id", now(), v."RateMode"
FROM (VALUES
    ('QL-01',       'Phí quản lý vận hành',        'BatBuoc',     'Chung', 'Thang',  'DienTich',  'm²',  'Tính theo diện tích căn hộ, áp dụng cho toàn Tòa A',        NULL::date,          'Chung'),
    ('BV-01',       'Phí bảo vệ và an ninh 24/7',  'BatBuoc',     'Chung', 'Thang',  'Ho',        'hộ',  'Bảo vệ cổng, tuần tra và camera công cộng',                 NULL::date,          'Chung'),
    ('VS-01',       'Phí vệ sinh và thu gom rác',  'BatBuoc',     'Chung', 'Thang',  'Ho',        'hộ',  'Dọn dẹp sảnh, hành lang và thu gom rác sinh hoạt',          NULL::date,          'Chung'),
    ('TM-01',       'Phí vận hành thang máy',      'BatBuoc',     'Chung', 'Thang',  'Ho',        'hộ',  'Bảo dưỡng định kỳ, điện và kiểm định thang máy',            NULL::date,          'Chung'),
    ('BT-01',       'Quỹ bảo trì chung cư',        'BaoTriRieng', 'Chung', 'Thang',  'DienTich',  'm²',  'Quỹ bảo trì riêng của Tòa A theo Nghị quyết cư dân',        NULL::date,          'Chung'),
    ('GX-XM',       'Phí gửi xe máy',              'BatBuoc',     'Chung', 'Thang',  'PhuongTien','xe',  'Áp dụng cho hộ có đăng ký gửi xe máy tại hầm B1',          NULL::date,          'Chung'),
    ('GX-OT',       'Phí gửi ô tô',                'BatBuoc',     'Chung', 'Thang',  'PhuongTien','xe',  'Áp dụng cho hộ có đăng ký gửi ô tô tại hầm B1',            NULL::date,          'Chung'),
    ('DIEN-EVN',    'Thu hộ tiền điện',            'ThuHo',       'Chung', 'Thang',  'ChiSo',     'kWh', 'Thu hộ theo hóa đơn EVN, áp biểu giá bậc thang',           NULL::date,          'BacThang'),
    ('NUOC-SAWACO', 'Thu hộ tiền nước',            'ThuHo',       'Chung', 'Thang',  'ChiSo',     'm³',  'Thu hộ theo hóa đơn SAWACO',                               NULL::date,          'Chung'),
    ('QUY-KHUYENHOC','Quỹ khuyến học cư dân',      'TuNguyen',    'Chung', 'MotLan', NULL,        NULL,  'Vận động tự nguyện học bổng cho con em cư dân',             DATE '2026-01-15',   'Chung')
) AS v("Code", "Name", "FeeType", "FeeScope", "FeeCycle", "CalculationBasis", "Unit", "Note", "EffectiveFrom", "RateMode")
CROSS JOIN LATERAL (SELECT "Id" FROM users ORDER BY "Id" LIMIT 1) AS u;

INSERT INTO fee_rates ("FeeItemId", "Rate", "EffectiveFrom", "EffectiveTo")
SELECT f."Id", r."Rate", d."EffectiveFrom", NULL
FROM (VALUES
    ('QL-01',       12000::numeric),
    ('BV-01',       90000::numeric),
    ('VS-01',       70000::numeric),
    ('TM-01',       55000::numeric),
    ('BT-01',        3000::numeric),
    ('GX-XM',      120000::numeric),
    ('GX-OT',      650000::numeric),
    ('NUOC-SAWACO', 24000::numeric)
) AS r("Code", "Rate")
JOIN fee_items f ON f."Code" = r."Code"
CROSS JOIN (SELECT DATE '2024-01-01' AS "EffectiveFrom") AS d;

-- Biểu giá điện bậc thang theo quy định hiện hành (đ/kWh).
INSERT INTO fee_tier_rates ("FeeItemId", "FromQty", "ToQty", "Rate", "EffectiveFrom", "EffectiveTo")
SELECT (SELECT "Id" FROM fee_items WHERE "Code" = 'DIEN-EVN'),
       t."FromQty", t."ToQty", t."Rate", DATE '2024-01-01', NULL
FROM (VALUES
    (0::numeric,   50::numeric, 1984::numeric),
    (50::numeric, 100::numeric, 2034::numeric),
    (100::numeric,150::numeric, 2173::numeric),
    (150::numeric,200::numeric, 2304::numeric),
    (200::numeric,300::numeric, 2429::numeric),
    (300::numeric,NULL::numeric,2494::numeric)
) AS t("FromQty", "ToQty", "Rate");

COMMIT;

-- Kiểm tra nhanh sau khi chạy.
SELECT
    (SELECT count(*) FROM buildings)  AS "ToaNha",
    (SELECT count(*) FROM apartments) AS "CanHo",
    (SELECT count(*) FROM households) AS "HoKhau",
    (SELECT count(*) FROM residents)  AS "NhanKhau",
    (SELECT count(*) FROM fee_items)  AS "KhoanThu";
