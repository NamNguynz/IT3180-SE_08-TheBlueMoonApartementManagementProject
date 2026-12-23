// Tab Dịch vụ của cổng cư dân (wwwroot/js/resident-portal.js, G6-5): xe đang gửi, phí gửi xe theo kỳ, chỉ số điện nước của hộ mình.
// Bố cục và màu sắc là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, flush, jsonResponse, loadPage } from './dom-stub.mjs';

const named = (tag, id, props = {}) => new FakeElement(tag, { id, ...props });
const rowsOf = (tbody) => tbody.children.map((row) => row.children.map((cell) => cell.textContent));

const services = {
    vehicles: [
        { vehicleType: 'Xe máy', plate: '29A112345', slotCode: 'B1-01-02', registeredAt: '2026-11-01T05:00:00Z' },
        { vehicleType: 'Xe đạp', plate: null, slotCode: null, registeredAt: '2026-11-02T05:00:00Z' }
    ],
    parkingFees: [
        { billingPeriodId: 1, year: 2026, month: 12, kind: 'PhiChungCu', code: 'GUIXE_XEMAY', name: 'Phí gửi xe máy', quantity: 2, rate: 70000, amount: 140000 }
    ],
    usages: [
        { providerName: 'EVN', serviceType: 'Dien', unit: 'kWh', year: 2026, month: 11, previousReading: 0, currentReading: 120, consumption: 120,
            billingPeriodId: 7, periodYear: 2026, periodMonth: 12, rate: 2375, amount: 285000, rateSource: 'BacThang' },
        { providerName: 'Cấp nước', serviceType: 'Nuoc', unit: 'm³', year: 2026, month: 10, previousReading: 5, currentReading: 15, consumption: 10,
            billingPeriodId: null, periodYear: null, periodMonth: null, rate: null, amount: null, rateSource: null }
    ]
};

/** Trang cư dân giả. withTab = false là trang khi cờ ServicesV2 tắt: không có nút tab lẫn khung Dịch vụ. */
const emptyParking = { maxSlots: 3, usedSlots: 0, vehicles: [], slots: [], vehicleTypes: [] };

function buildPage({ withTab = true } = {}) {
    const claimForm = fakeForm('rpClaimForm', { mode: new FakeElement('select', { name: 'mode', value: 'link' }) });
    claimForm.querySelectorAll = () => [];
    const parts = {
        claimForm,
        root: named('div', 'rpTabHousehold', { className: 'resident-portal' }),
        duesPanel: named('div', 'rpTabDues', { className: 'tab-panel is-active' }),
        servicesBtn: new FakeElement('button', { id: 'rpTabServicesBtn', dataset: { rpTab: 'rpTabServices' } }),
        servicesPanel: named('div', 'rpTabServices', { className: 'tab-panel' }),
        error: named('p', 'rpServicesError', { hidden: true }),
        content: named('div', 'rpServicesContent'),
        vehicles: named('tbody', 'rpVehicleList'), vehicleEmpty: named('p', 'rpVehicleEmpty', { hidden: true }),
        fees: named('tbody', 'rpParkingFeeList'), feeEmpty: named('p', 'rpParkingFeeEmpty', { hidden: true }),
        usages: named('tbody', 'rpUsageList'), usageEmpty: named('p', 'rpUsageEmpty', { hidden: true })
    };
    parts.elements = [parts.root, parts.duesPanel, claimForm];
    if (withTab) {
        parts.elements.push(parts.servicesBtn, parts.servicesPanel, parts.error, parts.content, parts.vehicles, parts.vehicleEmpty,
            parts.fees, parts.feeEmpty, parts.usages, parts.usageEmpty);
    }
    return parts;
}

/** Nạp trang; servicesResponse(): phản hồi cho GET /api/cu-dan/dich-vu (có thể là Promise). */
async function open({ withTab = true, servicesResponse = () => jsonResponse(200, services) } = {}) {
    const page = buildPage({ withTab });
    const tools = await loadPage('resident-portal.js', {
        elements: page.elements,
        rootId: 'rpTabHousehold',
        absent: ['rpTabServices', 'rpServicesError', 'rpServicesContent'],
        respond: (url) => {
            if (url === '/api/cu-dan/dich-vu') return servicesResponse();
            if (url === '/api/cu-dan/gui-xe') return jsonResponse(200, emptyParking);
            if (url === '/api/cu-dan/ho-cua-toi') return jsonResponse(404, {});
            return jsonResponse(200, []);
        }
    });
    return { page, ...tools };
}

const servicesCalls = (ctx) => ctx.requests.filter((r) => r.url.startsWith('/api/cu-dan/dich-vu')).length;

test('tab Dịch vụ: vẽ xe đang gửi, phí gửi xe theo kỳ và chỉ số điện nước, kèm biển số, chỗ đỗ, tên kỳ và ghi chú đơn giá', async () => {
    const { page } = await open();

    assert.deepEqual(rowsOf(page.vehicles), [
        ['Xe máy', '29A112345', 'B1-01-02', '01/11/2026'],
        ['Xe đạp', 'Không có biển', 'Chưa gán chỗ', '02/11/2026']
    ]);
    assert.deepEqual(rowsOf(page.fees), [['Phí chung cư 12/2026', 'GUIXE_XEMAY – Phí gửi xe máy', '2', '70.000 đ', '140.000 đ']]);
    assert.deepEqual(rowsOf(page.usages), [
        ['11/2026', 'Điện', 'EVN', '0', '120', '120 kWh', 'Thu hộ 12/2026', '2.375 đ (bình quân các bậc)', '285.000 đ'],
        ['10/2026', 'Nước', 'Cấp nước', '5', '15', '10 m³', 'Chưa vào kỳ', '—', '—']
    ]);
    assert.deepEqual([page.vehicleEmpty.hidden, page.feeEmpty.hidden, page.usageEmpty.hidden, page.error.hidden, page.content.hidden],
        [true, true, true, true, false]);
});

test('tab Dịch vụ: hộ chưa có gì thì hiện câu báo rỗng cho từng bảng', async () => {
    const { page } = await open({ servicesResponse: () => jsonResponse(200, { vehicles: [], parkingFees: [], usages: [] }) });

    assert.deepEqual([page.vehicles.children.length, page.fees.children.length, page.usages.children.length], [0, 0, 0]);
    assert.deepEqual([page.vehicleEmpty.hidden, page.feeEmpty.hidden, page.usageEmpty.hidden], [false, false, false]);
});

test('tab Dịch vụ: tài khoản chưa liên kết hộ (404) hiện lời của máy chủ và ẩn các bảng', async () => {
    const { page } = await open({
        servicesResponse: () => jsonResponse(404, { code: 'NOT_FOUND', message: 'Tài khoản chưa được liên kết với hộ gia đình nào.' })
    });

    assert.equal(page.error.hidden, false);
    assert.equal(page.error.textContent, 'Tài khoản chưa được liên kết với hộ gia đình nào.');
    assert.equal(page.content.hidden, true);
});

test('tab Dịch vụ: tính năng không khả dụng (400) hiện thông báo, lần tải sau thành công thì thông báo mất', async () => {
    let unavailable = true;
    const ctx = await open({
        servicesResponse: () => (unavailable
            ? jsonResponse(400, { code: 'FEATURE_UNAVAILABLE', message: 'Tính năng không khả dụng.' })
            : jsonResponse(200, services))
    });
    assert.equal(ctx.page.error.textContent, 'Tính năng không khả dụng.');
    assert.equal(ctx.page.content.hidden, true);

    unavailable = false;
    await ctx.emitEnhancedLoad({ elements: ctx.page.elements, rootId: 'rpTabHousehold' });

    assert.equal(ctx.page.error.hidden, true);
    assert.equal(ctx.page.content.hidden, false);
    assert.equal(ctx.page.vehicles.children.length, 2);
});

test('lỗi không có lời nhắn: hiện câu mặc định thay vì để trống', async () => {
    const { page } = await open({ servicesResponse: () => jsonResponse(500, null) });

    assert.equal(page.error.textContent, 'Không tải được dịch vụ của hộ.');
});

test('cờ tắt (không có tab Dịch vụ): không gọi API dịch vụ, các phần khác của cổng vẫn tải', async () => {
    const ctx = await open({ withTab: false });

    assert.equal(servicesCalls(ctx), 0);
    assert.ok(ctx.requests.some((r) => r.url === '/api/cu-dan/khoan-can-dong'));
});

test('bấm tab Dịch vụ: hiện khung Dịch vụ, tắt khung đang mở', async () => {
    const { page, dispatch } = await open();

    await dispatch('click', page.servicesBtn);

    assert.equal(page.servicesPanel.classList.contains('is-active'), true);
    assert.equal(page.duesPanel.classList.contains('is-active'), false);
    assert.equal(page.servicesBtn.classList.contains('is-active'), true);
    assert.equal(page.servicesBtn.getAttribute('aria-selected'), 'true');
});

test('Blazor chuyển lại trang cư dân (enhancedload): DOM mới được tải lại dịch vụ, không gắn trùng sự kiện', async () => {
    const ctx = await open();
    const clicks = ctx.listenerCount('click');

    const next = buildPage();
    await ctx.emitEnhancedLoad({ elements: next.elements, rootId: 'rpTabHousehold' });

    assert.equal(next.vehicles.children.length, 2);
    assert.equal(servicesCalls(ctx), 2);
    assert.equal(ctx.listenerCount('click'), clicks);
    assert.equal(ctx.blazorListenerCount('enhancedload'), 1);

    // Bấm tab trên DOM mới vẫn chạy, và chỉ chạy một lần
    await ctx.dispatch('click', next.servicesBtn);
    assert.equal(next.servicesPanel.classList.contains('is-active'), true);
});

test('đang tải dịch vụ mà người dùng đã sang trang khác: bỏ kết quả, không lỗi, không ghi vào trang mới', async () => {
    const releases = [];
    const ctx = await open({
        servicesResponse: () => new Promise((resolve) => releases.push(() => resolve(jsonResponse(200, services))))
    });

    // Trang mới không có tab Dịch vụ (vd: rời khỏi trang cư dân)
    await ctx.emitEnhancedLoad({ elements: buildPage({ withTab: false }).elements, rootId: 'rpTabHousehold' });
    releases.forEach((release) => release());
    await flush();

    assert.equal(ctx.page.vehicles.children.length, 0);
    assert.equal(servicesCalls(ctx), 1);
});
