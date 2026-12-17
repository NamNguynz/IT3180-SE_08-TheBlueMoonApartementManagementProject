// Tự động hóa phần chạy trên trình duyệt của trang Điện nước (wwwroot/js/utilities.js, PBI-040):
// nhà cung cấp, đơn giá của khoản thu hộ (giá chung, theo loại căn hộ, bậc thang), giá riêng của căn hộ, tra giá,
// phần Kế toán chỉ xem, và chạy đúng sau khi Blazor chuyển trang (enhancedload).
// Bố cục, màu sắc và phần F5 / Back / Forward thật trên trình duyệt là bước chạy tay (cần Blazor runtime thật).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, fakeSelect, jsonResponse, loadPage, flush } from './dom-stub.mjs';

// ===== Trang giả =====

const TABS = [
    ['Providers', 'utTabProviders'],
    ['Rates', 'utTabRates'],
    ['Readings', 'utTabReadings']
];

const input = (props = {}) => new FakeElement('input', { value: '', ...props });

/** Trang Điện nước giả với đúng các id và data-ut-tab của UtilitiesPage.razor. admin = có các phần chỉ dành cho BQT. */
function buildPage({ admin = true } = {}) {
    const elements = [];
    const add = (element) => { elements.push(element); return element; };
    const el = (tag, id, props = {}) => add(new FakeElement(tag, { id, ...props }));

    const root = el('section', 'utilityPage');
    const alertBox = el('div', 'utAlert', { className: 'alert', hidden: true });
    root.append(alertBox);

    const buttons = {};
    const panels = {};
    TABS.forEach(([name, panelId], index) => {
        const button = el('button', `${panelId}Btn`, {
            className: index === 0 ? 'tab-button is-active' : 'tab-button', dataset: { utTab: panelId }
        });
        button.setAttribute('aria-selected', String(index === 0));
        const panel = el('div', panelId, { className: index === 0 ? 'tab-panel is-active' : 'tab-panel' });
        root.append(button, panel);
        buttons[name] = button;
        panels[name] = panel;
    });

    const providersEmpty = el('div', 'utProvidersEmpty', { hidden: true });
    const providerRows = el('tbody', 'utProviderRows');
    panels.Providers.append(providersEmpty, providerRows);

    const ratesEmpty = el('div', 'utRatesEmpty', { hidden: true });
    const ratesArea = el('div', 'utRatesArea', { hidden: true });
    const feeProvider = add(fakeSelect({ id: 'utFeeProvider' }));
    const feeNone = el('div', 'utFeeNone', { hidden: true });
    const feeNoneText = el('p', 'utFeeNoneText');
    const feeView = el('div', 'utFeeView', { hidden: true });
    const feeTitle = el('h2', 'utFeeTitle');
    const feePrices = el('div', 'utFeePrices');
    const historyRows = el('tbody', 'utHistoryRows');
    const ownRatesEmpty = el('p', 'utOwnRatesEmpty', { hidden: true });
    const ownRateRows = el('tbody', 'utOwnRateRows');
    const lookupFields = { apartmentId: fakeSelect({}), date: input() };
    const lookupForm = add(fakeForm('utLookupForm', lookupFields));
    const lookupResult = el('p', 'utLookupResult', { hidden: true });
    feeNone.append(feeNoneText);
    feeView.append(feeTitle, feePrices, historyRows, ownRatesEmpty, ownRateRows, lookupForm, lookupResult);
    ratesArea.append(feeProvider, feeNone, feeView);
    panels.Rates.append(ratesEmpty, ratesArea);

    const readingsEmpty = el('div', 'utReadingsEmpty', { hidden: true });
    panels.Readings.append(readingsEmpty);

    const page = {
        elements, root, alertBox, buttons, panels, providersEmpty, providerRows, ratesEmpty, ratesArea, feeProvider,
        feeNone, feeNoneText, feeView, feeTitle, feePrices, historyRows, ownRatesEmpty, ownRateRows,
        lookupForm, lookupFields, lookupResult, readingsEmpty
    };
    if (!admin) return page;

    const providerFields = {
        name: input(),
        serviceType: fakeSelect({ value: 'Dien' }, [['Dien', 'Điện'], ['Nuoc', 'Nước'], ['Internet', 'Internet']]),
        unit: input(),
        phone: input(),
        bankAccount: input()
    };
    const providerForm = add(fakeForm('utProviderForm', providerFields));
    const providerTitle = el('h2', 'utProviderFormTitle');
    const providerSubmit = el('button', 'utProviderSubmit');
    const providerCancel = el('button', 'utProviderCancel', { hidden: true });
    panels.Providers.append(providerForm, providerTitle, providerSubmit, providerCancel);

    const feeCreateOpen = el('button', 'utFeeCreateOpen');
    const feeChangeOpen = el('button', 'utFeeChangeOpen');
    feeNone.append(feeCreateOpen);
    feeView.append(feeChangeOpen);

    const feeFields = {
        code: input(), name: input(), mode: fakeSelect({}), effectiveFrom: input(),
        rate: input(), rate_CanHo: input(), rate_Kiot: input(), rate_Penthouse: input()
    };
    const feeForm = add(fakeForm('utFeeForm', feeFields));
    feeForm.hidden = true;
    const feeFormTitle = el('h2', 'utFeeFormTitle');
    const feeSubmit = el('button', 'utFeeSubmit');
    const feeCodeBlock = el('div', 'utFeeCodeBlock');
    const commonBlock = el('div', 'utCommonBlock');
    const typedBlock = el('div', 'utTypedBlock', { hidden: true });
    const tierBlock = el('div', 'utTierBlock', { hidden: true });
    const tierRows = el('div', 'utTierRows');
    const tierAdd = el('button', 'utTierAdd');
    const tierRemove = el('button', 'utTierRemove');
    const feeCancel = el('button', 'utFeeCancel');
    feeForm.append(feeFormTitle, feeCodeBlock, commonBlock, typedBlock, tierBlock, feeSubmit, feeCancel);
    tierBlock.append(tierRows, tierAdd, tierRemove);
    ratesArea.append(feeForm);

    const ownFields = { apartmentId: fakeSelect({}), rate: input(), effectiveFrom: input() };
    const ownRateForm = add(fakeForm('utOwnRateForm', ownFields));
    const stopFields = { effectiveTo: input() };
    const ownStopForm = add(fakeForm('utOwnStopForm', stopFields));
    ownStopForm.hidden = true;
    const ownStopTarget = el('p', 'utOwnStopTarget');
    const ownStopCancel = el('button', 'utOwnStopCancel');
    ownStopForm.append(ownStopTarget, ownStopCancel);
    feeView.append(ownRateForm, ownStopForm);

    Object.assign(page, {
        providerForm, providerFields, providerTitle, providerSubmit, providerCancel,
        feeCreateOpen, feeChangeOpen, feeForm, feeFields, feeFormTitle, feeSubmit, feeCodeBlock, commonBlock,
        typedBlock, tierBlock, tierRows, tierAdd, tierRemove, feeCancel,
        ownRateForm, ownFields, ownStopForm, stopFields, ownStopTarget, ownStopCancel
    });
    return page;
}

// ===== Dữ liệu và API giả =====

const tier = (fromQty, toQty, rate, effectiveFrom, effectiveTo = null) =>
    ({ id: 1, fromQty, toQty, rate, effectiveFrom, effectiveTo });

function sampleData() {
    return {
        providers: [
            { id: 1, name: 'Điện lực', serviceType: 'Dien', phone: '0901234567', bankAccount: '1234567890', unit: 'kWh', isActive: true },
            { id: 2, name: 'Nước sạch', serviceType: 'Nuoc', phone: null, bankAccount: null, unit: 'm³', isActive: true },
            { id: 3, name: 'Internet X', serviceType: 'Internet', phone: null, bankAccount: null, unit: 'gói', isActive: true },
            { id: 4, name: 'Điện cũ', serviceType: 'Dien', phone: null, bankAccount: null, unit: 'kWh', isActive: false },
            { id: 5, name: 'Điện phụ', serviceType: 'Dien', phone: null, bankAccount: null, unit: 'kWh', isActive: true },
            { id: 6, name: 'Internet Y', serviceType: 'Internet', phone: null, bankAccount: null, unit: 'gói', isActive: true }
        ],
        fees: [
            { id: 1, code: 'PHI_DV', name: 'Phí dịch vụ', feeType: 'BatBuoc', unit: 'm²', rates: [], typeRates: [], tierRates: [], apartmentRates: [] },
            {
                id: 10, code: 'DIEN_1', name: 'Tiền điện – Điện lực', feeType: 'ThuHo', unit: 'kWh', serviceProviderId: 1,
                // Giá đang áp dụng là bậc thang (2020 đến 2999); từ 2999 đổi sang giá theo loại căn hộ; trước 2020 là giá chung
                rates: [{ id: 1, rate: 2000, effectiveFrom: '2019-01-01', effectiveTo: '2020-01-01' }],
                typeRates: [
                    { id: 1, apartmentType: 'CanHo', rate: 15000, effectiveFrom: '2999-01-01', effectiveTo: null },
                    { id: 2, apartmentType: 'Kiot', rate: 20000, effectiveFrom: '2999-01-01', effectiveTo: null },
                    { id: 3, apartmentType: 'Penthouse', rate: 30000, effectiveFrom: '2999-01-01', effectiveTo: null }
                ],
                tierRates: [
                    tier(0, 50, 2000, '2020-01-01', '2999-01-01'),
                    tier(50, 100, 2500, '2020-01-01', '2999-01-01'),
                    tier(100, null, 3000, '2020-01-01', '2999-01-01')
                ],
                apartmentRates: [
                    { id: 1, apartmentId: 101, apartmentCode: 'A-101', rate: 2200, effectiveFrom: '2020-01-01', effectiveTo: null },
                    { id: 2, apartmentId: 202, apartmentCode: 'B-202', rate: 2100, effectiveFrom: '2019-01-01', effectiveTo: '2020-01-01' }
                ]
            },
            {
                id: 11, code: 'NET_3', name: 'Tiền internet – Internet X', feeType: 'ThuHo', unit: 'gói', serviceProviderId: 3,
                rates: [{ id: 2, rate: 200000, effectiveFrom: '2020-01-01', effectiveTo: null }],
                typeRates: [], tierRates: [], apartmentRates: []
            }
        ],
        households: [
            { householdId: 5, householdNumber: 'HK-05', apartmentCode: 'A-101', apartmentId: 101 },
            { householdId: 6, householdNumber: 'HK-06', apartmentCode: 'B-202', apartmentId: 202 }
        ],
        applied: {
            feeItemId: 10, apartmentId: 101, apartmentCode: 'A-101', date: '2026-12-20', source: 'GiaRieng',
            rate: 2200, tiers: null, effectiveFrom: '2020-01-01'
        }
    };
}

/** fetch giả theo phương thức và đường dẫn. override(method, path, body, url) trả phản hồi riêng, hoặc undefined để dùng mặc định. */
function fakeApi(data, override = () => undefined) {
    return (url, init) => {
        const method = init.method ?? 'GET';
        const [path] = url.split('?');
        const body = init.body ? JSON.parse(init.body) : undefined;
        const custom = override(method, path, body, url);
        if (custom !== undefined) return custom;

        if (method === 'GET') {
            if (path === '/api/dien-nuoc') return jsonResponse(200, data.providers);
            if (path === '/api/khoan-thu') return jsonResponse(200, data.fees);
            if (path === '/api/ky-thu/ho-gia-dinh') return jsonResponse(200, data.households);
            if (path.endsWith('/gia-ap-dung')) return jsonResponse(200, data.applied);
        }
        return jsonResponse(200, {});
    };
}

/** Nạp trang với dữ liệu mẫu; trả cả trang giả lẫn công cụ của loadPage. */
async function open({ admin = true, data, override, ...options } = {}) {
    const page = buildPage({ admin });
    const sample = data ?? sampleData();
    const tools = await loadPage('utilities.js', { elements: page.elements, respond: fakeApi(sample, override), ...options });
    await flush();
    return { page, data: sample, ...tools };
}

const pad = (value) => String(value).padStart(2, '0');
const isoDay = (date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
const todayIso = () => isoDay(new Date());
const tomorrowIso = () => { const d = new Date(); d.setDate(d.getDate() + 1); return isoDay(d); };

const writes = (requests) => requests.filter((r) => (r.init.method ?? 'GET') !== 'GET');
const bodyOf = (request) => JSON.parse(request.init.body);
const rowTexts = (row, count) => row.children.slice(0, count).map((td) => td.children[0]?.textContent ?? td.textContent);
const buttonsOf = (row, index) => row.children[index].children;
const lines = (box) => box.children.map((line) => line.textContent);

/** Chọn một giá trị trong ô select rồi phát sự kiện change như trình duyệt. */
async function choose(tools, select, value) {
    select.value = String(value);
    await tools.dispatch('change', select);
}

// ===== Nạp trang và tab =====

test('nạp trang: gọi API nhà cung cấp và khoản thu một lần, chưa gọi danh sách hộ; bảng nhà cung cấp có đủ cột', async () => {
    const { page, requests } = await open();

    assert.deepEqual(requests.map((r) => r.url), ['/api/dien-nuoc', '/api/khoan-thu']);
    assert.equal(requests[0].init.credentials, 'same-origin');
    assert.equal(requests[0].init.headers.Accept, 'application/json');
    assert.equal(page.providerRows.children.length, 6);
    // Số tài khoản hiện đầy đủ cho người có quyền xem (BQT, Kế toán)
    assert.deepEqual(rowTexts(page.providerRows.children[0], 6),
        ['Điện lực', 'Điện', 'kWh', '0901234567', '1234567890', 'Đang dùng']);
    assert.deepEqual(rowTexts(page.providerRows.children[1], 6),
        ['Nước sạch', 'Nước', 'm³', '—', '—', 'Đang dùng']);
    assert.equal(rowTexts(page.providerRows.children[3], 6)[5], 'Ngừng dùng');
    assert.equal(page.providersEmpty.hidden, true);
    assert.equal(page.alertBox.hidden, true);
});

test('chưa có nhà cung cấp: hiện trạng thái rỗng ở tab Nhà cung cấp và Đơn giá, ẩn vùng đơn giá', async () => {
    const data = { ...sampleData(), providers: [], fees: [] };
    const { page } = await open({ data });

    assert.equal(page.providersEmpty.hidden, false);
    assert.equal(page.ratesEmpty.hidden, false);
    assert.equal(page.ratesArea.hidden, true);
    assert.equal(page.readingsEmpty.hidden, false);
});

test('bấm lần lượt từng tab: chỉ tab và panel được bấm là active, aria-selected theo đúng tab', async () => {
    const { page, dispatch } = await open();

    for (const [clicked] of TABS) {
        await dispatch('click', page.buttons[clicked]);

        for (const [name] of TABS) {
            const active = name === clicked;
            assert.equal(page.buttons[name].classList.contains('is-active'), active, `tab ${name} khi bấm ${clicked}`);
            assert.equal(page.buttons[name].getAttribute('aria-selected'), String(active), `aria ${name} khi bấm ${clicked}`);
            assert.equal(page.panels[name].classList.contains('is-active'), active, `panel ${name} khi bấm ${clicked}`);
        }
    }
});

test('mở tab Đơn giá: mới gọi danh sách hộ, chỉ một lần dù mở nhiều lần; ô chọn căn hộ có đủ lựa chọn', async () => {
    const { page, requests, dispatch } = await open();
    const households = () => requests.filter((r) => r.url === '/api/ky-thu/ho-gia-dinh');
    assert.equal(households().length, 0);

    await dispatch('click', page.buttons.Rates);
    await dispatch('click', page.buttons.Providers);
    await dispatch('click', page.buttons.Rates);

    assert.equal(households().length, 1);
    for (const select of [page.lookupFields.apartmentId, page.ownFields.apartmentId]) {
        assert.deepEqual(select.options.map((o) => [o.value, o.textContent]),
            [['', 'Chọn căn hộ'], ['101', 'A-101 – hộ HK-05'], ['202', 'B-202 – hộ HK-06']]);
    }
});

// ===== Nhà cung cấp =====

test('thêm nhà cung cấp: gửi đúng dữ liệu, xóa form, đọc lại danh sách', async () => {
    const { page, requests, dispatch } = await open();
    const f = page.providerFields;
    assert.equal(f.unit.value, 'kWh'); // loại mặc định là điện nên gợi ý kWh

    f.name.value = ' Công ty điện ';
    f.phone.value = '';
    f.bankAccount.value = '1234567890';
    await dispatch('submit', page.providerForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/dien-nuoc');
    assert.equal(sent.init.method, 'POST');
    assert.deepEqual(bodyOf(sent), {
        name: 'Công ty điện', unit: 'kWh', phone: null, bankAccount: '1234567890', serviceType: 'Dien'
    });
    assert.equal(f.name.value, '');
    assert.equal(page.alertBox.textContent, 'Đã thêm nhà cung cấp.');
    assert.deepEqual(requests.slice(-2).map((r) => r.url), ['/api/dien-nuoc', '/api/khoan-thu']);
});

test('đổi loại dịch vụ: gợi ý đơn vị theo loại, nhưng không ghi đè đơn vị người dùng tự nhập', async () => {
    const { page, dispatch } = await open();
    const f = page.providerFields;

    await choose({ dispatch }, f.serviceType, 'Nuoc');
    assert.equal(f.unit.value, 'm³');
    await choose({ dispatch }, f.serviceType, 'Internet');
    assert.equal(f.unit.value, 'gói');

    f.unit.value = 'bộ';
    await choose({ dispatch }, f.serviceType, 'Dien');
    assert.equal(f.unit.value, 'bộ');
});

test('sửa nhà cung cấp: điền form, khóa loại dịch vụ, gửi PUT giữ nguyên trạng thái; Hủy trả form về trạng thái thêm', async () => {
    const { page, requests, dispatch } = await open();
    const f = page.providerFields;

    await dispatch('click', buttonsOf(page.providerRows.children[0], 6)[0]);

    assert.deepEqual([f.name.value, f.serviceType.value, f.unit.value, f.phone.value, f.bankAccount.value],
        ['Điện lực', 'Dien', 'kWh', '0901234567', '1234567890']);
    assert.equal(f.serviceType.disabled, true);
    assert.equal(page.providerTitle.textContent, 'Sửa nhà cung cấp Điện lực');
    assert.equal(page.providerCancel.hidden, false);

    f.bankAccount.value = '999999';
    await dispatch('submit', page.providerForm);
    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/dien-nuoc/1');
    assert.equal(sent.init.method, 'PUT');
    assert.deepEqual(bodyOf(sent), {
        name: 'Điện lực', unit: 'kWh', phone: '0901234567', bankAccount: '999999', isActive: true
    });

    await dispatch('click', buttonsOf(page.providerRows.children[0], 6)[0]);
    await dispatch('click', page.providerCancel);
    assert.equal(f.serviceType.disabled, false);
    assert.equal(page.providerTitle.textContent, 'Thêm nhà cung cấp');
    assert.equal(page.providerCancel.hidden, true);
    assert.equal(f.name.value, '');
});

test('ngừng và dùng lại nhà cung cấp: gửi PUT đủ trường với trạng thái đảo ngược', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch('click', buttonsOf(page.providerRows.children[0], 6)[1]);
    await dispatch('click', buttonsOf(page.providerRows.children[3], 6)[1]);

    const [stop, resume] = writes(requests);
    assert.equal(stop.url, '/api/dien-nuoc/1');
    assert.deepEqual(bodyOf(stop), {
        name: 'Điện lực', phone: '0901234567', bankAccount: '1234567890', unit: 'kWh', isActive: false
    });
    assert.equal(resume.url, '/api/dien-nuoc/4');
    assert.equal(bodyOf(resume).isActive, true);
});

test('máy chủ từ chối khi thêm nhà cung cấp: hiện đúng thông báo, giữ nguyên form để sửa', async () => {
    const message = 'Đã có nhà cung cấp cùng tên trong loại dịch vụ này.';
    const { page, dispatch } = await open({
        override: (method) => (method === 'POST' ? jsonResponse(409, { code: 'CONFLICT', message }) : undefined)
    });
    page.providerFields.name.value = 'Điện lực';

    await dispatch('submit', page.providerForm);

    assert.equal(page.alertBox.textContent, message);
    assert.equal(page.providerFields.name.value, 'Điện lực');
});

// ===== Đơn giá của khoản thu hộ =====

test('đơn giá: hiện cách tính đang áp dụng, giá sắp áp dụng, lịch sử theo thứ tự mới đến cũ và giá riêng của căn', async () => {
    const { page } = await open();

    assert.equal(page.feeProvider.value, '1');
    assert.equal(page.feeView.hidden, false);
    assert.equal(page.feeNone.hidden, true);
    assert.equal(page.feeTitle.textContent, 'DIEN_1 – Tiền điện – Điện lực (đơn vị: kWh)');
    assert.deepEqual(lines(page.feePrices), [
        'Đang áp dụng (từ 01/01/2020): Bậc thang (đ / kWh): 0–50: 2.000; 50–100: 2.500; trên 100: 3.000',
        'Sắp áp dụng từ 01/01/2999: Theo loại căn hộ (đ / kWh): Căn hộ ở 15.000; Kiot 20.000; Penthouse 30.000'
    ]);
    assert.deepEqual(page.historyRows.children.map((row) => rowTexts(row, 4)), [
        ['Theo loại căn hộ', 'Căn hộ ở 15.000; Kiot 20.000; Penthouse 30.000', '01/01/2999', '—'],
        ['Bậc thang', '0–50: 2.000; 50–100: 2.500; trên 100: 3.000', '01/01/2020', '01/01/2999'],
        ['Giá chung', '2.000 đ', '01/01/2019', '01/01/2020']
    ]);
    assert.deepEqual(page.ownRateRows.children.map((row) => rowTexts(row, 4)), [
        ['A-101', '2.200 đ / kWh', '01/01/2020', '—'],
        ['B-202', '2.100 đ / kWh', '01/01/2019', '01/01/2020']
    ]);
    // Chỉ giá còn hiệu lực mới có nút ngừng
    assert.deepEqual(page.ownRateRows.children.map((row) => buttonsOf(row, 4).map((b) => b.textContent)),
        [['Ngừng giá'], []]);
});

test('đơn giá gói cố định của internet: hiện giá chung kèm đơn vị', async () => {
    const { page, dispatch } = await open();

    await choose({ dispatch }, page.feeProvider, 3);

    assert.deepEqual(lines(page.feePrices), ['Đang áp dụng (từ 01/01/2020): Giá chung: 200.000 đ / gói']);
    assert.equal(page.ownRatesEmpty.hidden, false);
});

test('nhà cung cấp chưa có khoản thu: hiện nút tạo; nhà cung cấp đã ngừng thì không có nút tạo', async () => {
    const { page, dispatch } = await open();

    await choose({ dispatch }, page.feeProvider, 2);
    assert.equal(page.feeNone.hidden, false);
    assert.equal(page.feeView.hidden, true);
    assert.equal(page.feeCreateOpen.hidden, false);
    assert.equal(page.feeNoneText.textContent, 'Nhà cung cấp này chưa có khoản thu.');

    await choose({ dispatch }, page.feeProvider, 4);
    assert.equal(page.feeCreateOpen.hidden, true);
    assert.equal(page.feeNoneText.textContent, 'Nhà cung cấp đã ngừng và chưa có khoản thu.');
});

test('tạo khoản thu theo loại căn hộ: gợi ý mã, tên, ngày hiệu lực; gửi đủ ba giá và các trường cố định', async () => {
    const tools = await open();
    const { page, requests, dispatch } = tools;
    await choose(tools, page.feeProvider, 2);

    await dispatch('click', page.feeCreateOpen);
    assert.equal(page.feeForm.hidden, false);
    assert.equal(page.feeFormTitle.textContent, 'Tạo khoản thu cho Nước sạch');
    assert.equal(page.feeCodeBlock.hidden, false);
    assert.equal(page.feeFields.code.value, 'NUOC_2');
    assert.equal(page.feeFields.name.value, 'Tiền nước – Nước sạch');
    assert.equal(page.feeFields.effectiveFrom.value, todayIso());
    assert.deepEqual(page.feeFields.mode.options.map((o) => o.value), ['Chung', 'TheoLoai', 'BacThang']);

    await choose(tools, page.feeFields.mode, 'TheoLoai');
    assert.deepEqual([page.commonBlock.hidden, page.typedBlock.hidden, page.tierBlock.hidden], [true, false, true]);
    page.feeFields.rate_CanHo.value = '15000';
    page.feeFields.rate_Kiot.value = '20000';
    page.feeFields.rate_Penthouse.value = '30000';
    await dispatch('submit', page.feeForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu');
    assert.equal(sent.init.method, 'POST');
    assert.deepEqual(bodyOf(sent), {
        code: 'NUOC_2', name: 'Tiền nước – Nước sạch', feeType: 'ThuHo', feeScope: 'Chung', feeCycle: 'Thang',
        calculationBasis: 'ChiSo', serviceProviderId: 2, unit: 'm³', rateMode: 'TheoLoai', effectiveFrom: todayIso(),
        typeRates: [
            { apartmentType: 'CanHo', rate: 15000 },
            { apartmentType: 'Kiot', rate: 20000 },
            { apartmentType: 'Penthouse', rate: 30000 }
        ]
    });
    assert.equal(page.feeForm.hidden, true);
    assert.equal(page.alertBox.textContent, 'Đã tạo khoản thu.');
    assert.deepEqual(requests.slice(-2).map((r) => r.url), ['/api/dien-nuoc', '/api/khoan-thu']);
});

test('tạo khoản thu bậc thang: nhãn "Từ" tự lấy mức "đến" của bậc trên, bậc cuối không giới hạn, gửi đúng các bậc', async () => {
    const tools = await open();
    const { page, requests, dispatch } = tools;
    await choose(tools, page.feeProvider, 5);
    await dispatch('click', page.feeCreateOpen);
    await choose(tools, page.feeFields.mode, 'BacThang');
    assert.equal(page.tierBlock.hidden, false);

    // Mỗi bậc là ba ô liên tiếp: nhãn "Từ", ô "đến", ô đơn giá
    const cells = () => page.tierRows.children;
    assert.equal(cells().length, 6);
    assert.deepEqual([cells()[0].textContent, cells()[3].textContent], ['Từ 0', 'Từ …']);
    assert.deepEqual([cells()[1].disabled, cells()[4].disabled], [false, true]);

    await dispatch('click', page.tierAdd);
    assert.equal(cells().length, 9);
    assert.deepEqual([cells()[1].disabled, cells()[4].disabled, cells()[7].disabled], [false, false, true]);

    cells()[1].value = '50';
    await dispatch('input', cells()[1]);
    cells()[4].value = '100';
    await dispatch('input', cells()[4]);
    assert.deepEqual([cells()[3].textContent, cells()[6].textContent], ['Từ 50', 'Từ 100']);
    cells()[2].value = '2000';
    cells()[5].value = '2500';
    cells()[8].value = '3000';
    await dispatch('submit', page.feeForm);

    const [sent] = writes(requests);
    const body = bodyOf(sent);
    assert.equal(sent.url, '/api/khoan-thu');
    assert.deepEqual([body.rateMode, body.code, body.serviceProviderId, body.calculationBasis],
        ['BacThang', 'DIEN_5', 5, 'ChiSo']);
    assert.deepEqual(body.tiers, [
        { fromQty: 0, toQty: 50, rate: 2000 },
        { fromQty: 50, toQty: 100, rate: 2500 },
        { fromQty: 100, toQty: null, rate: 3000 }
    ]);
});

test('xóa bậc cuối: luôn còn ít nhất một bậc, và bậc còn lại là bậc không giới hạn', async () => {
    const tools = await open();
    const { page, dispatch } = tools;
    await choose(tools, page.feeProvider, 5);
    await dispatch('click', page.feeCreateOpen);
    await choose(tools, page.feeFields.mode, 'BacThang');

    await dispatch('click', page.tierRemove);
    await dispatch('click', page.tierRemove);

    assert.equal(page.tierRows.children.length, 3);
    assert.equal(page.tierRows.children[1].disabled, true);
});

test('bậc thang thiếu mức "đến" hoặc đơn giá: báo ngay trên trang, không gửi lên máy chủ', async () => {
    const tools = await open();
    const { page, requests, dispatch } = tools;
    await choose(tools, page.feeProvider, 5);
    await dispatch('click', page.feeCreateOpen);
    await choose(tools, page.feeFields.mode, 'BacThang');
    const cells = page.tierRows.children;
    cells[2].value = '2000';
    cells[5].value = '2500';

    await dispatch('submit', page.feeForm);
    assert.equal(page.alertBox.textContent, 'Bậc 1: hãy nhập mức dùng đến.');

    cells[1].value = '50';
    cells[2].value = '';
    await dispatch('submit', page.feeForm);
    assert.equal(page.alertBox.textContent, 'Bậc 1: hãy nhập đơn giá.');
    assert.equal(writes(requests).length, 0);
});

test('internet là gói cố định: không có lựa chọn bậc thang, tạo khoản gửi cơ sở tính theo hộ', async () => {
    const tools = await open();
    const { page, requests, dispatch } = tools;
    await choose(tools, page.feeProvider, 6);

    await dispatch('click', page.feeCreateOpen);
    assert.deepEqual(page.feeFields.mode.options.map((o) => o.value), ['Chung', 'TheoLoai']);
    assert.equal(page.feeFields.code.value, 'NET_6');
    page.feeFields.rate.value = '200000';
    await dispatch('submit', page.feeForm);

    const body = bodyOf(writes(requests)[0]);
    assert.deepEqual([body.calculationBasis, body.unit, body.rateMode, body.rate], ['Ho', 'gói', 'Chung', 200000]);
});

test('đổi đơn giá của khoản đã có: ẩn ô mã và tên, hiệu lực mặc định từ ngày mai, gửi tới đúng khoản', async () => {
    const tools = await open();
    const { page, requests, dispatch } = tools;
    await choose(tools, page.feeProvider, 3);

    await dispatch('click', page.feeChangeOpen);
    assert.equal(page.feeFormTitle.textContent, 'Đổi đơn giá NET_3');
    assert.equal(page.feeCodeBlock.hidden, true);
    assert.equal(page.feeFields.effectiveFrom.value, tomorrowIso());
    assert.equal(page.feeSubmit.textContent, 'Lưu đơn giá');
    page.feeFields.rate.value = '250000';
    await dispatch('submit', page.feeForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu/11/don-gia');
    assert.deepEqual(bodyOf(sent), { rateMode: 'Chung', effectiveFrom: tomorrowIso(), rate: 250000 });
    assert.equal(page.alertBox.textContent, 'Đã đổi đơn giá.');
});

test('nút Hủy đóng form khoản thu; đổi nhà cung cấp cũng đóng form đang mở', async () => {
    const tools = await open();
    const { page, dispatch } = tools;

    await dispatch('click', page.feeChangeOpen);
    assert.equal(page.feeForm.hidden, false);
    await dispatch('click', page.feeCancel);
    assert.equal(page.feeForm.hidden, true);

    await dispatch('click', page.feeChangeOpen);
    await choose(tools, page.feeProvider, 3);
    assert.equal(page.feeForm.hidden, true);
});

// ===== Giá riêng của căn hộ và tra giá =====

test('đặt giá riêng cho căn hộ: gửi đúng dữ liệu; chưa chọn căn hộ thì báo và không gửi', async () => {
    const { page, requests, dispatch } = await open();
    await dispatch('click', page.buttons.Rates);

    await dispatch('submit', page.ownRateForm);
    assert.equal(page.alertBox.textContent, 'Hãy chọn căn hộ cần đặt giá riêng.');
    assert.equal(writes(requests).length, 0);

    page.ownFields.apartmentId.value = '202';
    page.ownFields.rate.value = '2000';
    await dispatch('submit', page.ownRateForm);

    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu/10/gia-rieng');
    assert.deepEqual(bodyOf(sent), { apartmentId: 202, rate: 2000, effectiveFrom: todayIso() });
    assert.equal(page.alertBox.textContent, 'Đã đặt giá riêng cho căn hộ.');
});

test('ngừng giá riêng: hiện form với căn hộ đúng, mặc định từ ngày mai, gửi tới đúng căn; Hủy đóng form', async () => {
    const { page, requests, dispatch } = await open();

    await dispatch('click', buttonsOf(page.ownRateRows.children[0], 4)[0]);
    assert.equal(page.ownStopForm.hidden, false);
    assert.match(page.ownStopTarget.textContent, /A-101/);
    assert.equal(page.stopFields.effectiveTo.value, tomorrowIso());

    await dispatch('click', page.ownStopCancel);
    assert.equal(page.ownStopForm.hidden, true);

    await dispatch('click', buttonsOf(page.ownRateRows.children[0], 4)[0]);
    await dispatch('submit', page.ownStopForm);
    const [sent] = writes(requests);
    assert.equal(sent.url, '/api/khoan-thu/10/gia-rieng/101/ngung');
    assert.deepEqual(bodyOf(sent), { effectiveTo: tomorrowIso() });
    assert.equal(page.alertBox.textContent, 'Đã ngừng giá riêng của căn A-101.');
    assert.equal(page.ownStopForm.hidden, true);
});

test('tra giá áp dụng: gọi đúng đường dẫn, hiện nguồn giá và số liệu theo từng loại', async () => {
    const data = sampleData();
    const { page, requests, dispatch } = await open({ data });
    await dispatch('click', page.buttons.Rates);
    page.lookupFields.apartmentId.value = '101';
    page.lookupFields.date.value = '2026-12-20';

    await dispatch('submit', page.lookupForm);
    assert.equal(requests.at(-1).url, '/api/khoan-thu/10/gia-ap-dung?canHo=101&ngay=2026-12-20');
    assert.equal(page.lookupResult.hidden, false);
    assert.equal(page.lookupResult.textContent,
        'Căn A-101 ngày 20/12/2026: Giá riêng của căn hộ 2.200 đ / kWh (hiệu lực từ 01/01/2020)');

    data.applied = {
        ...data.applied, apartmentCode: 'B-202', source: 'BacThang', rate: null,
        tiers: [{ fromQty: 0, toQty: 50, rate: 2000 }, { fromQty: 50, toQty: 100, rate: 2500 }, { fromQty: 100, toQty: null, rate: 3000 }]
    };
    await dispatch('submit', page.lookupForm);
    assert.equal(page.lookupResult.textContent,
        'Căn B-202 ngày 20/12/2026: Bậc thang (đ / kWh): 0–50: 2.000; 50–100: 2.500; trên 100: 3.000');

    data.applied = { ...data.applied, source: 'TheoLoai', tiers: null, rate: 15000 };
    await dispatch('submit', page.lookupForm);
    assert.match(page.lookupResult.textContent, /Theo loại căn hộ 15\.000 đ \/ kWh/);

    data.applied = { ...data.applied, source: 'Chung', rate: 2000 };
    await dispatch('submit', page.lookupForm);
    assert.match(page.lookupResult.textContent, /Giá chung 2\.000 đ \/ kWh/);
});

test('tra giá khi chưa chọn căn hộ hoặc máy chủ báo không có giá: báo lỗi, ẩn kết quả cũ', async () => {
    const message = 'Không có đơn giá hiệu lực vào ngày này.';
    const { page, requests, dispatch } = await open({
        override: (method, path) => (path.endsWith('/gia-ap-dung') ? jsonResponse(404, { code: 'NOT_FOUND', message }) : undefined)
    });
    await dispatch('click', page.buttons.Rates);
    const lookups = () => requests.filter((r) => r.url.includes('/gia-ap-dung')).length;

    await dispatch('submit', page.lookupForm);
    assert.equal(page.alertBox.textContent, 'Hãy chọn căn hộ cần tra giá.');
    assert.equal(lookups(), 0);

    page.lookupFields.apartmentId.value = '101';
    page.lookupResult.hidden = false;
    await dispatch('submit', page.lookupForm);
    assert.equal(page.alertBox.textContent, message);
    assert.equal(page.lookupResult.hidden, true);
});

// ===== Kế toán chỉ xem =====

test('Kế toán: thấy bảng, giá và lịch sử, tra giá được, nhưng không có nút hay form ghi nào', async () => {
    const { page, requests, dispatch } = await open({ admin: false });

    assert.equal(page.providerRows.children.length, 6);
    assert.deepEqual(page.providerRows.children.map((row) => row.children[6].children.length), [0, 0, 0, 0, 0, 0]);
    assert.equal(page.feeView.hidden, false);
    assert.equal(lines(page.feePrices).length, 2);
    assert.deepEqual(page.ownRateRows.children.map((row) => buttonsOf(row, 4).length), [0, 0]);

    await dispatch('click', page.buttons.Rates);
    page.lookupFields.apartmentId.value = '101';
    page.lookupFields.date.value = '2026-12-20';
    await dispatch('submit', page.lookupForm);

    assert.equal(page.lookupResult.hidden, false);
    assert.equal(writes(requests).length, 0);
});

// ===== Điều hướng và lỗi =====

test('trang không có khung gốc (trang khác): không gọi API, bấm nút lạ không làm gì', async () => {
    const { requests, dispatch } = await loadPage('utilities.js', {
        elements: [], respond: fakeApi(sampleData())
    });
    const stray = new FakeElement('button', { dataset: { utTab: 'utTabRates' } });

    await dispatch('click', stray);

    assert.equal(requests.length, 0);
    assert.equal(stray.classList.contains('is-active'), false);
});

test('Blazor chuyển sang trang Điện nước mới (enhancedload): nạp lại, tab và nút trên DOM mới chạy, không gắn trùng sự kiện', async () => {
    const { requests, dispatch, emitEnhancedLoad, listenerCount, blazorListenerCount } = await open();
    const second = buildPage();

    await emitEnhancedLoad({ elements: second.elements });

    assert.equal(requests.length, 4);
    assert.equal(second.providerRows.children.length, 6);
    await dispatch('click', second.buttons.Readings);
    assert.equal(second.buttons.Readings.classList.contains('is-active'), true);
    assert.equal(second.panels.Readings.classList.contains('is-active'), true);
    assert.equal(second.buttons.Providers.classList.contains('is-active'), false);
    await dispatch('click', buttonsOf(second.providerRows.children[3], 6)[1]);
    assert.equal(writes(requests).length, 1);
    for (const type of ['click', 'submit', 'change', 'input']) assert.equal(listenerCount(type), 1, type);
    assert.equal(blazorListenerCount('enhancedload'), 1);
});

test('Blazor chuyển sang trang khác (không có khung gốc): không gọi API nữa', async () => {
    const { requests, emitEnhancedLoad } = await open();

    await emitEnhancedLoad({ elements: [] });

    assert.equal(requests.length, 2);
});

test('đang chờ API mà người dùng đã sang trang khác: không lỗi, không ghi vào trang mới', async () => {
    const page = buildPage();
    const releases = [];
    const { emitEnhancedLoad } = await loadPage('utilities.js', {
        elements: page.elements,
        respond: (url) => new Promise((resolve) => {
            releases.push(() => resolve(fakeApi(sampleData())(url, {})));
        })
    });
    const other = new FakeElement('section', { id: 'otherPage' });

    await emitEnhancedLoad({ elements: [other] });
    releases.forEach((release) => release());
    await flush();

    assert.equal(other.children.length, 0);
    assert.equal(page.providerRows.children.length, 0);
});

test('API trả 400 FEATURE_UNAVAILABLE: hiện thông báo, không dựng bảng, không hiện trạng thái rỗng', async () => {
    const { page } = await open({
        override: () => jsonResponse(400, { code: 'FEATURE_UNAVAILABLE', message: 'Tính năng không khả dụng.' })
    });

    assert.equal(page.alertBox.hidden, false);
    assert.equal(page.alertBox.textContent, 'Tính năng không khả dụng.');
    assert.equal(page.providerRows.children.length, 0);
    assert.equal(page.providersEmpty.hidden, true);
    assert.equal(page.ratesEmpty.hidden, true);
});

test('API trả 401: về trang đăng nhập và quay lại đúng trang này', async () => {
    const { page, location } = await open({
        override: () => jsonResponse(401, null),
        pathname: '/dich-vu/dien-nuoc'
    });

    // Hai API nạp song song nên có thể chuyển hướng hai lần, cùng về một đích
    assert.ok(location.assigned.length >= 1);
    assert.ok(location.assigned.every((url) => url === '/login?ReturnUrl=%2Fdich-vu%2Fdien-nuoc'));
    assert.equal(page.alertBox.hidden, true);
});
