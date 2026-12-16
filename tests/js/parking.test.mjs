// Tự động hóa phần chạy trên trình duyệt của trang Gửi xe (wwwroot/js/parking.js, PBI-039):
// nạp dữ liệu, chuyển tab, lưới chỗ đỗ (tô, kéo tô, zoom, lưu), gán hộ, phương tiện, loại xe, và chạy đúng sau khi
// Blazor chuyển trang (enhancedload). Phần F5 / Back / Forward, thao tác chuột thật và bố cục là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, fakeSelect, jsonResponse, loadPage, flush } from './dom-stub.mjs';

// ===== Trang giả =====

/** Ô nhập giả trong form; name không cần vì form.elements tra theo khóa. */
const input = (props = {}) => new FakeElement('input', { value: '', ...props });

/** Trang Gửi xe giả với đúng các id và data-* của ParkingPage.razor. admin = có các phần chỉ dành cho BQT. */
function buildParkingPage({ admin = true } = {}) {
    const elements = [];
    const add = (element) => { elements.push(element); return element; };
    const el = (tag, id, props = {}) => add(new FakeElement(tag, { id, ...props }));

    const root = el('section', 'parkingPage');
    const alertBox = el('div', 'pkAlert', { className: 'alert', hidden: true });
    const zonesBtn = el('button', 'pkTabZonesBtn', { className: 'tab-button is-active', dataset: { pkTab: 'pkTabZones' } });
    const vehiclesBtn = el('button', 'pkTabVehiclesBtn', { className: 'tab-button', dataset: { pkTab: 'pkTabVehicles' } });
    const zonesPanel = el('div', 'pkTabZones', { className: 'tab-panel is-active' });
    const vehiclesPanel = el('div', 'pkTabVehicles', { className: 'tab-panel' });
    zonesBtn.setAttribute('aria-selected', 'true');
    vehiclesBtn.setAttribute('aria-selected', 'false');
    root.append(alertBox, zonesBtn, vehiclesBtn, zonesPanel, vehiclesPanel);

    const feesBtn = el('button', 'pkTabFeesBtn', { className: 'tab-button', dataset: { pkTab: 'pkTabFees' } });
    const feesPanel = el('div', 'pkTabFees', { className: 'tab-panel' });
    const feeRows = el('tbody', 'pkFeeRows');
    feesPanel.append(feeRows);
    root.append(feesBtn, feesPanel);

    const zonesEmpty = el('div', 'pkZonesEmpty', { hidden: true });
    const zoneArea = el('div', 'pkZoneArea', { hidden: true });
    const zoneSelect = add(fakeSelect({ id: 'pkZoneSelect' }));
    const zoom = el('input', 'pkZoom', { value: '40' });
    const grid = el('div', 'pkGrid');
    zoneArea.append(zoneSelect, zoom, grid);
    zonesPanel.append(zonesEmpty, zoneArea);

    const searchHousehold = fakeSelect({ id: 'pkFilterHousehold' });
    const searchPlate = input();
    const searchForm = add(fakeForm('pkSearchForm', { householdId: searchHousehold, plate: searchPlate }));
    add(searchHousehold);
    const searchClear = el('button', 'pkSearchClear');
    const vehiclesEmpty = el('div', 'pkVehiclesEmpty', { hidden: true });
    const vehicleRows = el('tbody', 'pkVehicleRows');
    vehiclesPanel.append(searchForm, searchClear, vehiclesEmpty, vehicleRows);

    const page = {
        elements, root, alertBox, zonesBtn, vehiclesBtn, zonesPanel, vehiclesPanel, zonesEmpty, zoneArea,
        zoneSelect, zoom, grid, searchForm, searchHousehold, searchPlate, searchClear, vehiclesEmpty, vehicleRows,
        feesBtn, feesPanel, feeRows
    };
    if (!admin) return page;

    const zoneForm = add(fakeForm('pkZoneForm',
        { code: input(), name: input(), rows: input(), cols: input(), note: input() }));
    zonesPanel.append(zoneForm);

    const toolbar = el('div', 'pkToolbar');
    const modeButton = (mode, active) => new FakeElement('button', {
        className: active ? 'btn-secondary is-active' : 'btn-secondary', dataset: { pkMode: mode }
    });
    const paintBtn = modeButton('ChoGuiXe', true);
    const eraseBtn = modeButton('Trong', false);
    const assignBtn = modeButton('assign', false);
    const pendingCount = el('span', 'pkPendingCount');
    const saveBtn = el('button', 'pkSave', { disabled: true });
    const discardBtn = el('button', 'pkDiscard', { disabled: true });
    toolbar.append(paintBtn, eraseBtn, assignBtn, pendingCount, saveBtn, discardBtn);

    const assignHousehold = fakeSelect({ id: 'pkAssignHousehold' });
    const assignForm = add(fakeForm('pkAssignForm', { householdId: assignHousehold }));
    assignForm.hidden = true;
    add(assignHousehold);
    const assignTarget = el('p', 'pkAssignTarget');
    const unassignBtn = el('button', 'pkUnassign', { hidden: true });
    const assignClose = el('button', 'pkAssignClose');
    assignForm.append(assignTarget, unassignBtn, assignClose);
    zoneArea.append(toolbar, assignForm);

    const formTitle = el('h2', 'pkVehicleFormTitle');
    const vehicleFields = {
        householdId: fakeSelect({}),
        vehicleTypeId: fakeSelect({}),
        plate: input({ required: false, placeholder: '' }),
        slotId: fakeSelect({})
    };
    const vehicleSubmit = el('button', 'pkVehicleSubmit');
    const vehicleForm = add(fakeForm('pkVehicleForm', vehicleFields, { submitButton: vehicleSubmit }));
    const vehicleCancel = el('button', 'pkVehicleCancel', { hidden: true });
    const typeForm = add(fakeForm('pkTypeForm', { name: input(), requiresPlate: input({ checked: true }) }));
    const typeRows = el('tbody', 'pkTypeRows');
    vehiclesPanel.append(formTitle, vehicleForm, vehicleCancel, typeForm, typeRows);

    const feeCreateFields = { code: input(), name: input(), rate: input(), effectiveFrom: input() };
    const feeCreateForm = add(fakeForm('pkFeeCreateForm', feeCreateFields));
    feeCreateForm.hidden = true;
    const feeCreateTitle = el('h2', 'pkFeeCreateTitle');
    const feeCreateCancel = el('button', 'pkFeeCreateCancel');
    feeCreateForm.append(feeCreateTitle, feeCreateCancel);
    const feeRateFields = { rate: input(), effectiveFrom: input() };
    const feeRateForm = add(fakeForm('pkFeeRateForm', feeRateFields));
    feeRateForm.hidden = true;
    const feeRateTitle = el('h2', 'pkFeeRateTitle');
    const feeRateCancel = el('button', 'pkFeeRateCancel');
    feeRateForm.append(feeRateTitle, feeRateCancel);
    feesPanel.append(feeCreateForm, feeRateForm);

    Object.assign(page, {
        zoneForm, toolbar, paintBtn, eraseBtn, assignBtn, pendingCount, saveBtn, discardBtn,
        assignForm, assignHousehold, assignTarget, unassignBtn, assignClose,
        vehicleForm, vehicleFields, vehicleSubmit, vehicleCancel, formTitle, typeForm, typeRows,
        feeCreateForm, feeCreateFields, feeCreateTitle, feeCreateCancel,
        feeRateForm, feeRateFields, feeRateTitle, feeRateCancel
    });
    return page;
}

// ===== Dữ liệu và API giả =====

const slot = (id, row, col, status, extra = {}) => ({
    id, row, col, code: `B1-0${row}-0${col}`, status, householdId: null, householdNumber: null, ...extra
});

function sampleData() {
    return {
        zones: [{ id: 1, code: 'B1', name: 'Hầm B1', rows: 2, cols: 3 }],
        zone: {
            id: 1, code: 'B1', name: 'Hầm B1', rows: 2, cols: 3,
            slots: [
                slot(11, 1, 1, 'Trong'), slot(12, 1, 2, 'Trong'), slot(13, 1, 3, 'ChoGuiXe'),
                slot(14, 2, 1, 'DaGanHo', { householdId: 5, householdNumber: 'HK-05' }),
                slot(15, 2, 2, 'Trong'), slot(16, 2, 3, 'Trong')
            ]
        },
        types: [
            { id: 1, name: 'Xe máy', requiresPlate: true, isActive: true },
            { id: 2, name: 'Xe đạp', requiresPlate: false, isActive: true },
            { id: 3, name: 'Xe lam', requiresPlate: true, isActive: false }
        ],
        households: [
            { householdId: 5, householdNumber: 'HK-05', memberCount: 4, limit: 3, activeVehicles: 1 },
            { householdId: 6, householdNumber: 'HK-06', memberCount: 2, limit: 1, activeVehicles: 1 },
            { householdId: 7, householdNumber: 'HK-07', memberCount: 0, limit: 0, activeVehicles: 0 }
        ],
        vehicles: [{
            id: 100, householdId: 5, householdNumber: 'HK-05', vehicleTypeId: 1, vehicleTypeName: 'Xe máy',
            plate: '29A12345', slotId: 14, slotCode: 'B1-02-01', isActive: true
        }],
        slots: [{ slotId: 14, code: 'B1-02-01', vehicleId: 100 }, { slotId: 17, code: 'B1-02-03', vehicleId: null }],
        fees: [
            {
                id: 500, code: 'GUIXE_XEMAY', name: 'Phí gửi xe máy', calculationBasis: 'PhuongTien', vehicleTypeId: 1,
                rates: [
                    { rate: 80000, effectiveFrom: '2999-01-01', effectiveTo: null },
                    { rate: 70000, effectiveFrom: '2020-01-01', effectiveTo: '2999-01-01' }
                ]
            },
            { id: 501, code: 'PHI_DV', name: 'Phí dịch vụ', calculationBasis: 'DienTich', vehicleTypeId: null, rates: [] }
        ]
    };
}

/** fetch giả theo phương thức và đường dẫn. override(method, path, body) trả phản hồi riêng, hoặc undefined để dùng mặc định. */
function fakeApi(data = sampleData(), override = () => undefined) {
    return (url, init) => {
        const method = init.method ?? 'GET';
        const [path] = url.split('?');
        const body = init.body ? JSON.parse(init.body) : undefined;
        const custom = override(method, path, body);
        if (custom !== undefined) return custom;

        if (method === 'GET') {
            if (path === '/api/khoan-thu') return jsonResponse(200, data.fees);
            if (path === '/api/gui-xe') return jsonResponse(200, data.zones);
            if (path === '/api/gui-xe/loai-xe') return jsonResponse(200, data.types);
            if (path === '/api/gui-xe/ho') return jsonResponse(200, data.households);
            if (path === '/api/gui-xe/xe') return jsonResponse(200, data.vehicles);
            if (path === '/api/gui-xe/o') return jsonResponse(200, data.slots);
            if (path.startsWith('/api/gui-xe/khu/')) return jsonResponse(200, structuredClone(data.zone));
        }
        const assign = /^\/api\/gui-xe\/o\/(\d+)\/ho$/.exec(path);
        if (assign) {
            const target = data.zone.slots.find((s) => s.id === Number(assign[1]));
            const household = data.households.find((h) => h.householdId === body.householdId);
            return jsonResponse(200, household
                ? { ...target, status: 'DaGanHo', householdId: household.householdId, householdNumber: household.householdNumber }
                : { ...target, status: 'ChoGuiXe', householdId: null, householdNumber: null });
        }
        return jsonResponse(200, path.endsWith('/khu') ? { ...data.zone, id: 2, code: 'B2' } : {});
    };
}

/** Nạp trang với dữ liệu mẫu; trả cả trang giả lẫn công cụ của loadPage. */
async function open({ admin = true, data, override, ...options } = {}) {
    const page = buildParkingPage({ admin });
    const sample = data ?? sampleData();
    const tools = await loadPage('parking.js', { elements: page.elements, respond: fakeApi(sample, override), ...options });
    await flush();
    return { page, data: sample, ...tools };
}

const cells = (page) => page.grid.children;
const writes = (requests) => requests.filter((r) => (r.init.method ?? 'GET') !== 'GET');
const bodyOf = (request) => JSON.parse(request.init.body);
const down = (node, extra = {}) => ['pointerdown', node, { button: 0, ...extra }];

// ===== Nạp trang =====

test('nạp trang: đọc đủ 4 danh sách rồi chi tiết bãi đầu, vẽ đủ ô đúng trạng thái', async () => {
    const { page, requests } = await open();

    assert.deepEqual(requests.map((r) => r.url), [
        '/api/gui-xe', '/api/gui-xe/loai-xe', '/api/gui-xe/ho', '/api/gui-xe/xe', '/api/gui-xe/khu/1'
    ]);
    assert.equal(requests[0].init.credentials, 'same-origin');
    assert.equal(requests[0].init.headers.Accept, 'application/json');
    assert.equal(cells(page).length, 6);
    assert.deepEqual(cells(page).map((c) => c.dataset.status),
        ['Trong', 'Trong', 'ChoGuiXe', 'DaGanHo', 'Trong', 'Trong']);
    assert.match(cells(page)[3].title, /B1-02-01 · Đã gán hộ · hộ HK-05/);
    assert.equal(page.grid.style.getPropertyValue('--pk-cols'), '3');
    assert.equal(page.zonesEmpty.hidden, true);
    assert.equal(page.zoneArea.hidden, false);
    assert.equal(page.vehicleRows.children.length, 1);
    assert.equal(page.vehiclesEmpty.hidden, true);
});

test('chưa có bãi, chưa có xe: hiện trạng thái rỗng và không đọc chi tiết bãi', async () => {
    const data = { ...sampleData(), zones: [], vehicles: [] };
    const { page, requests } = await open({ data });

    assert.equal(requests.length, 4);
    assert.equal(page.zonesEmpty.hidden, false);
    assert.equal(page.zoneArea.hidden, true);
    assert.equal(page.vehiclesEmpty.hidden, false);
    assert.equal(page.alertBox.hidden, true);
});

test('bấm tab Phương tiện: tab và panel đổi đúng, aria-selected theo đúng tab', async () => {
    const { page, dispatch } = await open();

    await dispatch('click', page.vehiclesBtn);

    assert.equal(page.vehiclesBtn.classList.contains('is-active'), true);
    assert.equal(page.vehiclesBtn.getAttribute('aria-selected'), 'true');
    assert.equal(page.zonesBtn.classList.contains('is-active'), false);
    assert.equal(page.zonesBtn.getAttribute('aria-selected'), 'false');
    assert.equal(page.vehiclesPanel.classList.contains('is-active'), true);
    assert.equal(page.zonesPanel.classList.contains('is-active'), false);
});

test('API trả 400 FEATURE_UNAVAILABLE: hiện thông báo, không vẽ lưới', async () => {
    const { page } = await open({
        override: () => jsonResponse(400, { code: 'FEATURE_UNAVAILABLE', message: 'Tính năng không khả dụng.' })
    });

    assert.equal(page.alertBox.hidden, false);
    assert.equal(page.alertBox.textContent, 'Tính năng không khả dụng.');
    assert.equal(cells(page).length, 0);
    assert.equal(page.zonesEmpty.hidden, true);
});

test('API trả 401: về trang đăng nhập và quay lại đúng trang này', async () => {
    const { page, location } = await open({ override: () => jsonResponse(401, null), pathname: '/dich-vu/gui-xe' });

    assert.equal(location.assigned[0], '/login?ReturnUrl=%2Fdich-vu%2Fgui-xe');
    assert.equal(page.alertBox.hidden, true);
});

// ===== Tô ô =====

test('bấm một ô trống: ô chờ lưu thành chỗ gửi xe, chưa gửi request ghi nào', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch(...down(cells(page)[0]));

    assert.equal(cells(page)[0].dataset.status, 'ChoGuiXe');
    assert.equal(cells(page)[0].classList.contains('pk-pending'), true);
    assert.equal(page.pendingCount.textContent, '1 ô chưa lưu');
    assert.equal(page.saveBtn.disabled, false);
    assert.equal(page.discardBtn.disabled, false);
    assert.equal(writes(requests).length, 0);
});

test('kéo qua nhiều ô theo tọa độ thì cả các ô đó được tô; nhả chuột rồi di tiếp không đổi gì', async () => {
    let grid;
    const { page, dispatch } = await open({ elementFromPoint: (x) => grid.children[x] });
    grid = page.grid;

    await dispatch(...down(cells(page)[0]));
    await dispatch('pointermove', cells(page)[0], { clientX: 1, clientY: 0 });
    await dispatch('pointermove', cells(page)[0], { clientX: 4, clientY: 0 });
    await dispatch('pointerup', cells(page)[4]);
    await dispatch('pointermove', cells(page)[0], { clientX: 5, clientY: 0 });

    assert.deepEqual(cells(page).map((c) => c.classList.contains('pk-pending')), [true, true, false, false, true, false]);
    assert.equal(page.pendingCount.textContent, '3 ô chưa lưu');
});

test('pointercancel (vd màn cảm ứng bị ngắt) cũng dừng tô', async () => {
    let grid;
    const { page, dispatch } = await open({ elementFromPoint: (x) => grid.children[x] });
    grid = page.grid;

    await dispatch(...down(cells(page)[0]));
    await dispatch('pointercancel', cells(page)[0]);
    await dispatch('pointermove', cells(page)[0], { clientX: 1, clientY: 0 });

    assert.equal(page.pendingCount.textContent, '1 ô chưa lưu');
});

test('ô đã gán hộ không bị tô, hiện gợi ý bỏ gán', async () => {
    const { page, dispatch } = await open();

    await dispatch(...down(cells(page)[3]));

    assert.equal(cells(page)[3].dataset.status, 'DaGanHo');
    assert.equal(page.saveBtn.disabled, true);
    assert.match(page.alertBox.textContent, /bỏ gán/);
});

test('chuột phải không tô ô', async () => {
    const { page, dispatch } = await open();

    await dispatch(...down(cells(page)[0], { button: 2 }));

    assert.equal(cells(page)[0].dataset.status, 'Trong');
});

test('chế độ xóa đưa chỗ gửi xe về ô trống; tô lại đúng trạng thái gốc thì hết thay đổi', async () => {
    const { page, dispatch } = await open();

    await dispatch('click', page.eraseBtn);
    assert.equal(page.eraseBtn.getAttribute('aria-pressed'), 'true');
    assert.equal(page.paintBtn.getAttribute('aria-pressed'), 'false');
    await dispatch(...down(cells(page)[2]));
    assert.equal(cells(page)[2].dataset.status, 'Trong');
    await dispatch('click', page.paintBtn);
    await dispatch(...down(cells(page)[2]));

    assert.equal(cells(page)[2].dataset.status, 'ChoGuiXe');
    assert.equal(page.pendingCount.textContent, 'Chưa có thay đổi');
    assert.equal(page.saveBtn.disabled, true);
});

test('hủy thay đổi: các ô về trạng thái đã lưu', async () => {
    const { page, dispatch } = await open();

    await dispatch(...down(cells(page)[0]));
    await dispatch('click', page.discardBtn);

    assert.equal(cells(page)[0].dataset.status, 'Trong');
    assert.equal(page.saveBtn.disabled, true);
});

test('lưu: mỗi trạng thái đích một lệnh PUT đúng danh sách ô, lưu xong hết thay đổi', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch(...down(cells(page)[0]));
    await dispatch(...down(cells(page)[1]));
    await dispatch('click', page.eraseBtn);
    await dispatch(...down(cells(page)[2]));
    await dispatch('click', page.saveBtn);
    await flush();

    const sent = writes(requests);
    assert.deepEqual(sent.map((r) => [r.init.method, r.url]), [['PUT', '/api/gui-xe/khu/1/o'], ['PUT', '/api/gui-xe/khu/1/o']]);
    assert.deepEqual(sent.map(bodyOf), [
        { slotIds: [11, 12], status: 'ChoGuiXe' },
        { slotIds: [13], status: 'Trong' }
    ]);
    assert.equal(sent[0].init.headers['Content-Type'], 'application/json');
    assert.equal(cells(page).filter((c) => c.classList.contains('pk-pending')).length, 0);
    assert.equal(page.saveBtn.disabled, true);
    assert.match(page.alertBox.textContent, /Đã lưu 3 ô/);
    assert.equal(page.alertBox.classList.contains('alert-success'), true);
});

test('lưu bị 409: hiện câu của server và giữ thay đổi chưa lưu', async () => {
    const { page, dispatch } = await open({
        override: (method) => method === 'PUT'
            ? jsonResponse(409, { code: 'CONFLICT', message: 'Chỗ B1-01-01 đã gán cho hộ.' })
            : undefined
    });

    await dispatch(...down(cells(page)[0]));
    await dispatch('click', page.saveBtn);
    await flush();

    assert.equal(page.alertBox.textContent, 'Chỗ B1-01-01 đã gán cho hộ.');
    assert.equal(cells(page)[0].classList.contains('pk-pending'), true);
    assert.equal(page.pendingCount.textContent, '1 ô chưa lưu');
    assert.equal(page.saveBtn.disabled, false);
});

test('zoom đổi --cell-size và giữ trong khoảng 28–64px', async () => {
    const { page, dispatch } = await open();
    const size = async (value) => {
        page.zoom.value = value;
        await dispatch('input', page.zoom);
        return page.grid.style.getPropertyValue('--cell-size');
    };

    assert.equal(page.grid.style.getPropertyValue('--cell-size'), '40px');
    assert.equal(await size('64'), '64px');
    assert.equal(await size('100'), '64px');
    assert.equal(await size('10'), '28px');
    assert.equal(await size('50'), '50px');
});

test('đổi bãi khi còn thay đổi chưa lưu: hỏi trước; không đồng ý thì giữ nguyên bãi và thay đổi', async () => {
    const data = sampleData();
    data.zones.push({ id: 2, code: 'B2', name: 'Hầm B2', rows: 1, cols: 1 });
    const { page, dispatch, requests, confirms } = await open({ data, confirm: () => false });

    await dispatch(...down(cells(page)[0]));
    page.zoneSelect.value = '2';
    await dispatch('change', page.zoneSelect);

    assert.equal(confirms.length, 1);
    assert.equal(page.zoneSelect.value, '1');
    assert.equal(requests.filter((r) => r.url === '/api/gui-xe/khu/2').length, 0);
    assert.equal(page.pendingCount.textContent, '1 ô chưa lưu');
});

// ===== Kế toán chỉ xem =====

test('Kế toán: không tô được, không gán được, bảng xe không có nút sửa/ngừng', async () => {
    const { page, requests, dispatch } = await open({ admin: false });

    await dispatch(...down(cells(page)[0]));
    await dispatch('click', cells(page)[2]);

    assert.equal(cells(page)[0].dataset.status, 'Trong');
    assert.equal(writes(requests).length, 0);
    const actions = page.vehicleRows.children[0].children.at(-1);
    assert.equal(actions.children.length, 0);
});

test('chỉ BQT đang ở chế độ tô mới chặn cuộn cảm ứng trên lưới', async () => {
    const admin = await open();
    const paintable = () => admin.page.grid.classList.contains('pk-paintable');
    assert.equal(paintable(), true);
    await admin.dispatch('click', admin.page.assignBtn);
    assert.equal(paintable(), false);
    await admin.dispatch('click', admin.page.eraseBtn);
    assert.equal(paintable(), true);

    const accountant = await open({ admin: false });
    assert.equal(accountant.page.grid.classList.contains('pk-paintable'), false);
});

// ===== Gán hộ =====

test('gán hộ: chọn ô chỗ gửi xe, gửi đúng householdId, ô đổi thành đã gán', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch('click', page.assignBtn);
    await dispatch('click', cells(page)[2]);
    assert.equal(page.assignForm.hidden, false);
    assert.equal(page.assignHousehold.options.length, 3);
    assert.match(page.assignHousehold.options[0].textContent, /HK-05 – còn 2\/3 xe/);
    assert.match(page.assignHousehold.options[2].textContent, /không có cư dân/);
    page.assignHousehold.value = '6';
    await dispatch('submit', page.assignForm);
    await flush();

    const [sent] = writes(requests);
    assert.equal(sent.init.method, 'PUT');
    assert.equal(sent.url, '/api/gui-xe/o/13/ho');
    assert.deepEqual(bodyOf(sent), { householdId: 6 });
    assert.equal(cells(page)[2].dataset.status, 'DaGanHo');
    assert.equal(page.assignForm.hidden, true);
    assert.match(page.alertBox.textContent, /cho hộ HK-06/);
});

test('bỏ gán: gửi householdId null, ô về chỗ gửi xe', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch('click', page.assignBtn);
    await dispatch('click', cells(page)[3]);
    assert.equal(page.unassignBtn.hidden, false);
    await dispatch('click', page.unassignBtn);
    await flush();

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/gui-xe/o/14/ho');
    assert.deepEqual(bodyOf(sent), { householdId: null });
    assert.equal(cells(page)[3].dataset.status, 'ChoGuiXe');
});

test('chế độ gán hộ: bấm ô trống thì báo chưa là chỗ gửi xe, không mở khung gán', async () => {
    const { page, dispatch } = await open();

    await dispatch('click', page.assignBtn);
    await dispatch('click', cells(page)[0]);

    assert.equal(page.assignForm.hidden, true);
    assert.match(page.alertBox.textContent, /chưa được đánh dấu/);
});

// ===== Phương tiện =====

test('form xe: hộ đủ xe hoặc không có cư dân bị khóa; chọn hộ thì nạp chỗ trống của hộ; gửi đúng dữ liệu', async () => {
    const { page, requests, dispatch } = await open();
    const { householdId, vehicleTypeId, plate, slotId } = page.vehicleFields;

    assert.deepEqual(householdId.options.map((o) => o.disabled), [false, false, true, true]);
    assert.deepEqual(vehicleTypeId.options.map((o) => o.textContent), ['Chọn loại xe', 'Xe máy', 'Xe đạp']);
    householdId.value = '5';
    await dispatch('change', householdId);
    await flush();
    assert.deepEqual(slotId.options.map((o) => o.value), ['', '17']);
    vehicleTypeId.value = '1';
    await dispatch('change', vehicleTypeId);
    assert.equal(plate.required, true);
    plate.value = '29a-999.99';
    slotId.value = '17';
    await dispatch('submit', page.vehicleForm);
    await flush();

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/gui-xe/xe');
    assert.equal(sent.init.method, 'POST');
    assert.deepEqual(bodyOf(sent), { householdId: 5, vehicleTypeId: 1, plate: '29a-999.99', slotId: 17 });
    assert.match(page.alertBox.textContent, /Đã đăng ký xe/);
    assert.equal(requests.filter((r) => r.url === '/api/gui-xe/ho').length, 2);
    assert.equal(requests.filter((r) => r.url === '/api/gui-xe/xe' && !r.init.method?.startsWith('P')).length, 2);
});

test('loại xe không cần biển: ô biển số không bắt buộc, gửi plate null', async () => {
    const { page, requests, dispatch } = await open();
    const { householdId, vehicleTypeId, plate } = page.vehicleFields;

    householdId.value = '5';
    vehicleTypeId.value = '2';
    await dispatch('change', vehicleTypeId);
    assert.equal(plate.required, false);
    await dispatch('submit', page.vehicleForm);
    await flush();

    assert.equal(bodyOf(writes(requests)[0]).plate, null);
});

test('lỗi VEHICLE_LIMIT: hiện đúng câu của server, không nạp lại', async () => {
    const message = 'Hộ HK-05 có 4 nhân khẩu nên được gửi tối đa 3 xe; đang có 3 xe.';
    const { page, requests, dispatch } = await open({
        override: (method) => method === 'POST' ? jsonResponse(409, { code: 'VEHICLE_LIMIT', message }) : undefined
    });
    page.vehicleFields.householdId.value = '5';
    page.vehicleFields.vehicleTypeId.value = '1';
    page.vehicleFields.plate.value = '29A99999';

    await dispatch('submit', page.vehicleForm);
    await flush();

    assert.equal(page.alertBox.textContent, message);
    assert.equal(page.alertBox.classList.contains('alert-success'), false);
    assert.equal(requests.filter((r) => r.url === '/api/gui-xe/ho').length, 1);
});

test('sửa xe: điền sẵn, khóa hộ, giữ chỗ đang dùng trong danh sách, gửi PUT không kèm hộ', async () => {
    const { page, requests, dispatch } = await open();
    const editButton = page.vehicleRows.children[0].children.at(-1).children[0];

    await dispatch('click', editButton);
    await flush();

    const { householdId, vehicleTypeId, plate, slotId } = page.vehicleFields;
    assert.equal(householdId.value, '5');
    assert.equal(householdId.disabled, true);
    assert.equal(vehicleTypeId.value, '1');
    assert.equal(plate.value, '29A12345');
    assert.equal(slotId.value, '14');
    assert.deepEqual(slotId.options.map((o) => o.value), ['', '14', '17']);
    assert.equal(page.vehicleCancel.hidden, false);
    plate.value = '30A11111';
    await dispatch('submit', page.vehicleForm);
    await flush();

    const [sent] = writes(requests);
    assert.equal(sent.init.method, 'PUT');
    assert.equal(sent.url, '/api/gui-xe/xe/100');
    assert.deepEqual(bodyOf(sent), { vehicleTypeId: 1, plate: '30A11111', slotId: 14 });
    assert.equal(householdId.disabled, false);
    assert.equal(page.vehicleCancel.hidden, true);
});

test('ngừng gửi: hỏi xác nhận; không đồng ý thì không gọi API, đồng ý thì POST ngừng', async () => {
    let answer = false;
    const { page, requests, dispatch, confirms } = await open({ confirm: () => answer });
    const stopButton = () => page.vehicleRows.children[0].children.at(-1).children[1];

    await dispatch('click', stopButton());
    assert.equal(writes(requests).length, 0);
    answer = true;
    await dispatch('click', stopButton());
    await flush();

    assert.equal(confirms.length, 2);
    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/gui-xe/xe/100/ngung');
    assert.equal(sent.init.method, 'POST');
});

test('tìm xe theo hộ và biển số: mã hóa đúng tham số; bỏ lọc thì đọc lại tất cả', async () => {
    const { page, requests, dispatch } = await open();
    page.searchHousehold.value = '5';
    page.searchPlate.value = ' 29a-123.45 ';

    await dispatch('submit', page.searchForm);
    await flush();
    assert.equal(requests.at(-1).url, '/api/gui-xe/xe?hoGiaDinh=5&bienSo=29a-123.45');

    await dispatch('click', page.searchClear);
    await flush();
    assert.equal(requests.at(-1).url, '/api/gui-xe/xe');
});

// ===== Loại xe và bãi =====

test('loại xe: thêm gửi tên và cần biển; ngừng dùng gửi isActive false', async () => {
    const { page, requests, dispatch } = await open();
    page.typeForm.elements.namedItem('name').value = 'Xe tải';
    page.typeForm.elements.namedItem('requiresPlate').checked = true;

    await dispatch('submit', page.typeForm);
    await flush();
    const toggle = page.typeRows.children[0].children.at(-1).children[0];
    await dispatch('click', toggle);
    await flush();

    const [added, toggled] = writes(requests);
    assert.equal(added.url, '/api/gui-xe/loai-xe');
    assert.deepEqual(bodyOf(added), { name: 'Xe tải', requiresPlate: true });
    assert.equal(toggled.url, '/api/gui-xe/loai-xe/1');
    assert.deepEqual(bodyOf(toggled), { name: 'Xe máy', requiresPlate: true, isActive: false });
});

test('tạo bãi: gửi đủ trường dạng số rồi mở bãi vừa tạo', async () => {
    const { page, requests, dispatch } = await open();
    const set = (name, value) => { page.zoneForm.elements.namedItem(name).value = value; };
    set('code', 'B2');
    set('name', 'Hầm B2');
    set('rows', '2');
    set('cols', '3');

    await dispatch('submit', page.zoneForm);
    await flush();

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/gui-xe/khu');
    assert.deepEqual(bodyOf(sent), { code: 'B2', name: 'Hầm B2', rows: 2, cols: 3, note: null });
    assert.equal(page.zoneSelect.value, '2');
    assert.equal(page.zoneForm.resetCount, 1);
});

// ===== Chuyển trang (enhancedload) =====

test('trang không có khung gốc (trang khác): không gọi API, bấm nút lạ không làm gì', async () => {
    const { requests, dispatch } = await loadPage('parking.js', { elements: [], respond: fakeApi() });
    const stray = new FakeElement('button', { dataset: { pkTab: 'pkTabVehicles' } });

    await dispatch('click', stray);

    assert.equal(requests.length, 0);
    assert.equal(stray.classList.contains('is-active'), false);
});

test('enhancedload sang trang Gửi xe mới: nạp lại, xóa thay đổi cũ, không gắn trùng sự kiện', async () => {
    const { page: first, dispatch, requests, emitEnhancedLoad, listenerCount, blazorListenerCount } = await open();
    await dispatch(...down(cells(first)[0]));
    const second = buildParkingPage();

    await emitEnhancedLoad({ elements: second.elements });
    await flush();

    assert.equal(requests.length, 10);
    assert.equal(cells(second).length, 6);
    assert.equal(cells(second).filter((c) => c.classList.contains('pk-pending')).length, 0);
    assert.equal(second.saveBtn.disabled, true);
    await dispatch(...down(cells(second)[1]));
    assert.equal(cells(second)[1].dataset.status, 'ChoGuiXe');
    assert.equal(second.pendingCount.textContent, '1 ô chưa lưu');
    for (const type of ['click', 'submit', 'change', 'input', 'pointerdown', 'pointermove', 'pointerup', 'pointercancel']) {
        assert.equal(listenerCount(type), 1, type);
    }
    assert.equal(blazorListenerCount('enhancedload'), 1);
});

test('enhancedload sang trang khác (không có khung gốc): không gọi API nữa', async () => {
    const { requests, emitEnhancedLoad } = await open();
    const before = requests.length;

    await emitEnhancedLoad({ elements: [] });

    assert.equal(requests.length, before);
});

test('đang chờ API mà người dùng đã sang trang khác: không lỗi, không ghi vào trang mới', async () => {
    const page = buildParkingPage();
    const pending = [];
    const { emitEnhancedLoad } = await loadPage('parking.js', {
        elements: page.elements,
        respond: (url, init) => new Promise((resolve) => pending.push(() => resolve(fakeApi()(url, init))))
    });
    const other = new FakeElement('section', { id: 'otherPage' });

    await emitEnhancedLoad({ elements: [other] });
    pending.forEach((release) => release());
    await flush();

    assert.equal(other.children.length, 0);
    assert.equal(cells(page).length, 0);
});

// ===== Phí gửi xe =====

const isoDay = (date) => [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map((part) => String(part).padStart(2, '0')).join('-');
const todayIso = () => isoDay(new Date());
const tomorrowIso = () => { const d = new Date(); d.setDate(d.getDate() + 1); return isoDay(d); };

const feeRequests = (requests) => requests.filter((r) => r.url.startsWith('/api/khoan-thu'));
const rowTexts = (row) => row.children.slice(0, 5).map((td) => td.children[0]?.textContent ?? td.textContent);
const rowButtons = (row) => row.children[5].children;

async function openFeeTab(options) {
    const tools = await open(options);
    await tools.dispatch('click', tools.page.feesBtn);
    return tools;
}

test('phí gửi xe: chỉ đọc khoản thu khi mở tab, ghép đúng loại xe với khoản và giá', async () => {
    const { page, requests, dispatch } = await open();
    assert.equal(feeRequests(requests).length, 0);

    await dispatch('click', page.feesBtn);

    assert.deepEqual(feeRequests(requests).map((r) => r.url), ['/api/khoan-thu']);
    assert.equal(page.feesPanel.classList.contains('is-active'), true);
    assert.deepEqual(page.feeRows.children.map(rowTexts), [
        ['Xe máy', 'Đang dùng', 'GUIXE_XEMAY – Phí gửi xe máy', '70.000 (từ 01/01/2999: 80.000)', '01/01/2020'],
        ['Xe đạp', 'Đang dùng', 'Chưa có khoản thu', '—', '—'],
        ['Xe lam', 'Ngừng dùng', 'Chưa có khoản thu', '—', '—']
    ]);
    assert.deepEqual(page.feeRows.children.map((row) => rowButtons(row).map((b) => b.textContent)),
        [['Đổi đơn giá'], ['Tạo khoản thu'], []]);
});

test('phí gửi xe: Kế toán chỉ xem, không có nút', async () => {
    const { page } = await openFeeTab({ admin: false });

    assert.equal(page.feeRows.children.length, 3);
    assert.deepEqual(page.feeRows.children.map((row) => rowButtons(row).length), [0, 0, 0]);
});

test('tạo khoản thu gửi xe: gợi ý mã và tên, gửi đúng dữ liệu, đọc lại danh sách', async () => {
    const { page, requests, dispatch } = await openFeeTab();

    await dispatch('click', rowButtons(page.feeRows.children[1])[0]);
    assert.equal(page.feeCreateForm.hidden, false);
    assert.equal(page.feeCreateTitle.textContent, 'Tạo khoản thu gửi xe cho Xe đạp');
    assert.equal(page.feeCreateFields.code.value, 'GUIXE_2');
    assert.equal(page.feeCreateFields.name.value, 'Phí gửi xe đạp');
    assert.equal(page.feeCreateFields.effectiveFrom.value, todayIso());

    page.feeCreateFields.rate.value = '20000';
    await dispatch('submit', page.feeCreateForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu');
    assert.equal(sent.init.method, 'POST');
    assert.deepEqual(bodyOf(sent), {
        code: 'GUIXE_2', name: 'Phí gửi xe đạp', feeType: 'BatBuoc', feeScope: 'Chung', feeCycle: 'Thang',
        calculationBasis: 'PhuongTien', vehicleTypeId: 2, unit: 'xe', rate: 20000, effectiveFrom: todayIso()
    });
    assert.equal(page.feeCreateForm.hidden, true);
    assert.equal(page.alertBox.textContent, 'Đã tạo khoản thu gửi xe cho Xe đạp.');
    assert.equal(feeRequests(requests).at(-1).init.method, 'GET');
});

test('đổi đơn giá: mặc định từ ngày mai, gửi đúng khoản; nút Hủy đóng form', async () => {
    const { page, requests, dispatch } = await openFeeTab();
    const changeButton = () => rowButtons(page.feeRows.children[0])[0];

    await dispatch('click', changeButton());
    await dispatch('click', page.feeRateCancel);
    assert.equal(page.feeRateForm.hidden, true);
    await dispatch('submit', page.feeRateForm);
    assert.equal(writes(requests).length, 0);

    await dispatch('click', changeButton());
    assert.equal(page.feeRateTitle.textContent, 'Đổi đơn giá GUIXE_XEMAY – Phí gửi xe máy');
    assert.equal(page.feeRateFields.effectiveFrom.value, tomorrowIso());
    page.feeRateFields.rate.value = '85000';
    await dispatch('submit', page.feeRateForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu/500/don-gia');
    assert.deepEqual(bodyOf(sent), { rateMode: 'Chung', rate: 85000, effectiveFrom: tomorrowIso() });
    assert.equal(page.alertBox.textContent, 'Đã đổi đơn giá GUIXE_XEMAY.');
});

test('tạo khoản bị máy chủ từ chối: hiện đúng thông báo, giữ form để sửa', async () => {
    const message = 'Loại xe Xe đạp đã có khoản thu gửi xe.';
    const { page, dispatch } = await openFeeTab({
        override: (method) => (method === 'POST' ? jsonResponse(409, { code: 'CONFLICT', message }) : undefined)
    });

    await dispatch('click', rowButtons(page.feeRows.children[1])[0]);
    page.feeCreateFields.rate.value = '20000';
    await dispatch('submit', page.feeCreateForm);

    assert.equal(page.alertBox.textContent, message);
    assert.equal(page.feeCreateForm.hidden, false);
});

test('phí gửi xe sau enhancedload: tab của trang mới vẫn đọc khoản thu, không gắn trùng sự kiện', async () => {
    const { requests, dispatch, emitEnhancedLoad, listenerCount } = await openFeeTab();
    const clicks = listenerCount('click');
    const next = buildParkingPage();

    await emitEnhancedLoad({ elements: next.elements });
    const before = feeRequests(requests).length;
    await dispatch('click', next.feesBtn);

    assert.equal(feeRequests(requests).length, before + 1);
    assert.equal(next.feeRows.children.length, 3);
    assert.equal(listenerCount('click'), clicks);
});
