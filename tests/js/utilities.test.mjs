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

    // Tab Chỉ số: thanh bước, form chọn (bước 1), bảng nhập (bước 2), xem lại và lưu (bước 3)
    const readingsEmpty = el('div', 'utReadingsEmpty', { hidden: true });
    const readingsArea = el('div', 'utReadingsArea');
    const stepMarks = [1, 2, 3].map((n) => el('li', `utStepMark${n}`, { className: n === 1 ? 'ut-step is-active' : 'ut-step' }));
    const pickFields = { providerId: fakeSelect({}), month: input() };
    const pickForm = add(fakeForm('utReadingPickForm', pickFields));
    const step2 = el('div', 'utReadingStep2', { hidden: true });
    const readingTitle = el('h2', 'utReadingTitle');
    const readingHint = el('p', 'utReadingHint');
    const readingSearch = el('input', 'utReadingSearch');
    const readingPendingOnly = el('input', 'utReadingPendingOnly', { checked: false });
    const readingRows = el('tbody', 'utReadingRows');
    const readingEmpty = el('p', 'utReadingEmpty', { hidden: true });
    const readingCount = el('p', 'utReadingCount');
    const back2 = el('button', 'utReadingBack2');
    const next2 = el('button', 'utReadingNext2');
    const step3 = el('div', 'utReadingStep3', { hidden: true });
    const reviewSummary = el('p', 'utReviewSummary');
    const reviewRows = el('tbody', 'utReviewRows');
    const back3 = el('button', 'utReadingBack3');
    const saveButton = el('button', 'utReadingSave');
    step2.append(readingTitle, readingHint, readingSearch, readingPendingOnly, readingRows, readingEmpty, readingCount, back2, next2);
    step3.append(reviewSummary, reviewRows, back3, saveButton);
    readingsArea.append(...stepMarks, pickForm, step2, step3);
    panels.Readings.append(readingsEmpty, readingsArea);

    const page = {
        elements, root, alertBox, buttons, panels, providersEmpty, providerRows, ratesEmpty, ratesArea, feeProvider,
        feeNone, feeNoneText, feeView, feeTitle, feePrices, historyRows, ownRatesEmpty, ownRateRows,
        lookupForm, lookupFields, lookupResult, readingsEmpty,
        readingsArea, stepMarks, pickForm, pickFields, step2, readingTitle, readingHint, readingSearch, readingPendingOnly,
        readingRows, readingEmpty, readingCount, back2, next2, step3, reviewSummary, reviewRows, back3, saveButton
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

/** Một hàng của GET /api/dien-nuoc/chi-so. */
function readingRow(householdId, apartmentCode, over = {}) {
    return {
        householdId, householdNumber: `HK-${pad(householdId)}`, apartmentCode, usageId: null,
        previousReading: null, previousFromHistory: false, currentReading: null, consumption: null,
        status: 'ChuaNhap', canChange: true, reason: null, ...over
    };
}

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
        readings: [
            // Có lịch sử: chỉ số cũ lấy từ tháng trước, không nhập tay
            readingRow(5, 'A-101', { previousReading: 130, previousFromHistory: true }),
            // Lần đầu của hộ: phải nhập chỉ số cũ
            readingRow(6, 'B-202', { previousReading: null, previousFromHistory: false }),
            // Đã nhập, còn sửa được (có lịch sử), và đã nhập lần đầu (sửa được cả chỉ số cũ)
            readingRow(7, 'C-303', {
                usageId: 21, previousReading: 100, previousFromHistory: true, currentReading: 130, consumption: 30, status: 'DaNhap'
            }),
            readingRow(8, 'D-404', {
                usageId: 22, previousReading: 10, previousFromHistory: false, currentReading: 40, consumption: 30, status: 'DaNhap'
            }),
            // Đã vào kỳ thu hộ, hoặc đã có chỉ số tháng sau: khóa, kèm lý do
            readingRow(9, 'E-505', {
                usageId: 23, previousReading: 0, previousFromHistory: false, currentReading: 20, consumption: 20,
                status: 'DaVaoKy', canChange: false, reason: 'Đã vào kỳ thu hộ tháng 01/2027.'
            }),
            readingRow(10, 'F-606', {
                previousReading: 50, previousFromHistory: true, canChange: false,
                reason: 'Hộ đã có chỉ số của tháng sau, không nhập bù được.'
            })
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
            if (path === '/api/dien-nuoc/chi-so') {
                const query = new URLSearchParams(url.split('?')[1]);
                const provider = data.providers.find((p) => p.id === Number(query.get('nhaCungCap')));
                return jsonResponse(200, {
                    providerId: provider.id, providerName: provider.name, serviceType: provider.serviceType, unit: provider.unit,
                    year: Number(query.get('nam')), month: Number(query.get('thang')), rows: data.readings
                });
            }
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

test('đặt giá riêng và tra giá có các option độc lập, kể cả sau khi chuyển tab', async () => {
    const { page, dispatch } = await open();
    await dispatch('click', page.buttons.Rates);
    const own = page.ownFields.apartmentId;
    const lookup = page.lookupFields.apartmentId;
    assert.equal(own.options.length, 3);
    assert.equal(lookup.options.length, 3);
    for (const [i, option] of own.options.entries()) {
        assert.notEqual(option, lookup.options[i]);
        assert.equal(option.parentElement, own);
        assert.equal(lookup.options[i].parentElement, lookup);
    }
    own.value = own.options[1].value;
    lookup.value = lookup.options[2].value;
    await dispatch('click', page.buttons.Providers);
    await dispatch('click', page.buttons.Rates);
    assert.equal(own.value, '101');
    assert.equal(lookup.value, '202');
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

// ===== Tab Chỉ số: nhập chỉ số công tơ theo 3 bước =====

const monthIso = (date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}`;
const monthsFromNow = (offset) => {
    const now = new Date();
    return monthIso(new Date(now.getFullYear(), now.getMonth() + offset, 1));
};
const previousMonthIso = () => monthsFromNow(-1);
/** "2026-11" → "11/2026" */
const monthLabel = (iso) => iso.split('-').reverse().join('/');
const readingsUrl = (providerId, month) => {
    const [year, mm] = month.split('-').map(Number);
    return `/api/dien-nuoc/chi-so?nhaCungCap=${providerId}&nam=${year}&thang=${mm}`;
};
/** Kỳ thu hộ lấy chỉ số của tháng này vào tháng sau. */
const nextMonthLabel = (iso) => monthLabel(monthsFromNowOf(iso, 1));
const monthsFromNowOf = (iso, offset) => {
    const [year, month] = iso.split('-').map(Number);
    return monthIso(new Date(year, month - 1 + offset, 1));
};

const rowOf = (page, code) => page.readingRows.children.find((tr) => tr.children[0].textContent === code);
const prevInput = (tr) => tr.children[2].children[0];
const curInput = (tr) => tr.children[3].children[0];
const usageText = (tr) => tr.children[4].textContent;
const statusText = (tr) => tr.children[5].children[0].textContent;
const noteText = (tr) => tr.children[6].children[0].textContent;
const noteButtons = (tr) => tr.children[6].children.slice(1);
const hasError = (tr) => tr.classList.contains('ut-row-error');

/** Gõ vào một ô và phát sự kiện input như trình duyệt. */
async function typeInto(ctx, input, value) {
    input.value = value;
    await ctx.dispatch('input', input);
}

/** Bước 1 → 2: chọn nhà cung cấp và tháng rồi bấm Tiếp. */
async function goToStep2(ctx, { providerId = '1', month = previousMonthIso() } = {}) {
    ctx.page.pickFields.providerId.value = providerId;
    ctx.page.pickFields.month.value = month;
    await ctx.dispatch('submit', ctx.page.pickForm);
}

const fillReadings = async (ctx) => {
    await typeInto(ctx, curInput(rowOf(ctx.page, 'A-101')), '160.5');
    await typeInto(ctx, prevInput(rowOf(ctx.page, 'B-202')), '50');
    await typeInto(ctx, curInput(rowOf(ctx.page, 'B-202')), '80');
};

test('tab Chỉ số, bước 1: chỉ có nhà cung cấp điện và nước, tháng mặc định là tháng trước và tối đa tháng này', async () => {
    const { page } = await open();

    const options = page.pickFields.providerId.children;
    assert.deepEqual(options.map((o) => o.value), ['1', '2', '4', '5']);
    assert.ok(options.every((o) => !o.textContent.includes('Internet')));
    assert.ok(options[0].textContent.includes('Điện lực') && options[0].textContent.includes('kWh'));
    assert.ok(options[2].textContent.includes('đã ngừng'));
    assert.equal(page.pickFields.providerId.value, '1');
    assert.equal(page.pickFields.month.value, previousMonthIso());
    assert.equal(page.pickFields.month.max, monthsFromNow(0));
    assert.deepEqual([page.pickForm.hidden, page.step2.hidden, page.step3.hidden], [false, true, true]);
    assert.deepEqual(page.stepMarks.map((m) => m.classList.contains('is-active')), [true, false, false]);
    assert.equal(page.readingsEmpty.hidden, true);
    assert.equal(page.readingsArea.hidden, false);
});

test('chỉ có nhà cung cấp internet: hiện trạng thái rỗng và ẩn khu nhập chỉ số', async () => {
    const data = { ...sampleData(), providers: sampleData().providers.filter((p) => p.serviceType === 'Internet') };
    const { page } = await open({ data });

    assert.equal(page.readingsEmpty.hidden, false);
    assert.equal(page.readingsArea.hidden, true);
});

test('bước 1 → 2: gọi đúng đường dẫn, hiện tiêu đề, gợi ý kỳ thu hộ tháng sau và đủ hàng với từng trạng thái', async () => {
    const ctx = await open();
    const month = previousMonthIso();

    await goToStep2(ctx);

    assert.equal(ctx.lastUrl(), readingsUrl(1, month));
    assert.deepEqual([ctx.page.pickForm.hidden, ctx.page.step2.hidden, ctx.page.step3.hidden], [true, false, true]);
    assert.deepEqual(ctx.page.stepMarks.map((m) => m.classList.contains('is-active')), [false, true, false]);
    assert.equal(ctx.page.stepMarks[0].classList.contains('is-done'), true);
    assert.equal(ctx.page.readingTitle.textContent, `Điện lực · Điện · tháng ${monthLabel(month)} (kWh)`);
    assert.ok(ctx.page.readingHint.textContent.includes(`kỳ thu hộ tháng ${nextMonthLabel(month)}`));
    assert.equal(ctx.page.readingRows.children.length, 6);

    // Hộ có lịch sử: chỉ số cũ là chữ, không nhập tay
    const withHistory = rowOf(ctx.page, 'A-101');
    assert.equal(withHistory.children[2].textContent, '130');
    assert.equal(prevInput(withHistory), undefined);
    assert.ok(curInput(withHistory));
    assert.equal(statusText(withHistory), 'Chưa nhập');
    // Hộ lần đầu: phải nhập cả chỉ số cũ
    const firstTime = rowOf(ctx.page, 'B-202');
    assert.ok(prevInput(firstTime) && curInput(firstTime));
    // Đã nhập: chữ, có nút Sửa
    const entered = rowOf(ctx.page, 'C-303');
    assert.deepEqual([entered.children[3].textContent, usageText(entered), statusText(entered)], ['130', '30', 'Đã nhập']);
    assert.deepEqual(noteButtons(entered).map((b) => b.textContent), ['Sửa']);
    // Đã vào kỳ hoặc đã có tháng sau: khóa, không ô nhập, không nút, có lý do
    for (const [code, status, reason] of [['E-505', 'Đã vào kỳ', 'Đã vào kỳ thu hộ tháng 01/2027.'],
        ['F-606', 'Chưa nhập', 'Hộ đã có chỉ số của tháng sau, không nhập bù được.']]) {
        const locked = rowOf(ctx.page, code);
        assert.equal(statusText(locked), status);
        assert.equal(noteText(locked), reason);
        assert.equal(curInput(locked), undefined);
        assert.equal(noteButtons(locked).length, 0);
    }
    assert.equal(ctx.page.alertBox.hidden, true);
});

test('bước 1: chưa chọn tháng hoặc chọn tháng chưa đến thì báo trên trang, không gọi máy chủ', async () => {
    const ctx = await open();
    const before = ctx.requests.length;

    await goToStep2(ctx, { month: '' });
    assert.equal(ctx.page.alertBox.textContent, 'Hãy chọn tháng tiêu thụ.');
    await goToStep2(ctx, { month: monthsFromNow(1) });
    assert.ok(ctx.page.alertBox.textContent.includes('chưa đến'));

    assert.equal(ctx.requests.length, before);
    assert.equal(ctx.page.pickForm.hidden, false);
});

test('bước 1: máy chủ từ chối tải bảng thì hiện thông báo và ở lại bước 1', async () => {
    const ctx = await open({
        override: (method, path) => (path === '/api/dien-nuoc/chi-so'
            ? jsonResponse(400, { code: 'INVALID', message: 'Internet tính theo gói cố định mỗi tháng, không có chỉ số.' })
            : undefined)
    });

    await goToStep2(ctx);

    assert.equal(ctx.page.alertBox.textContent, 'Internet tính theo gói cố định mỗi tháng, không có chỉ số.');
    assert.deepEqual([ctx.page.pickForm.hidden, ctx.page.step2.hidden], [false, true]);
});

test('gõ chỉ số: lượng dùng tự tính, hàng sai tô đỏ kèm lý do và khóa nút Tiếp, sửa lại thì hết lỗi', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    const a = rowOf(ctx.page, 'A-101');
    const b = rowOf(ctx.page, 'B-202');
    assert.equal(ctx.page.next2.disabled, true);

    await typeInto(ctx, curInput(a), '160.5');
    assert.equal(usageText(a), '30,5');
    assert.equal(hasError(a), false);
    assert.equal(ctx.page.next2.disabled, false);
    assert.equal(ctx.page.readingCount.textContent, 'Đã điền 1 / 2 hộ có thể nhập.');

    // Hộ lần đầu: chỉ số mới nhỏ hơn chỉ số cũ
    await typeInto(ctx, prevInput(b), '50');
    await typeInto(ctx, curInput(b), '40');
    assert.equal(hasError(b), true);
    assert.equal(noteText(b), 'Chỉ số mới nhỏ hơn chỉ số cũ (50).');
    assert.equal(usageText(b), '—');
    assert.equal(ctx.page.next2.disabled, true);
    assert.equal(ctx.page.readingCount.textContent, 'Đã điền 2 / 2 hộ có thể nhập, 1 hàng chưa hợp lệ.');

    await typeInto(ctx, curInput(b), '70');
    assert.equal(hasError(b), false);
    assert.equal(noteText(b), '');
    assert.equal(usageText(b), '20');
    assert.equal(ctx.page.next2.disabled, false);
});

test('gõ chỉ số sai định dạng hoặc thiếu chỉ số cũ của hộ lần đầu: báo đúng lý do', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    const a = rowOf(ctx.page, 'A-101');
    const b = rowOf(ctx.page, 'B-202');

    for (const bad of ['1.234', '-5', '100000000', 'abc', '1e3']) {
        await typeInto(ctx, curInput(a), bad);
        assert.equal(hasError(a), true, bad);
        assert.ok(noteText(a).startsWith('Chỉ số mới phải là số từ 0 đến 99.999.999,99'), bad);
    }
    // Định dạng đúng (kể cả dấu phẩy thập phân và mức tối đa) thì không lỗi; A-101 có chỉ số cũ 130
    for (const good of ['130', '130,5', '131.25', '99999999.99']) {
        await typeInto(ctx, curInput(a), good);
        assert.equal(hasError(a), false, good);
    }
    // Đúng định dạng nhưng nhỏ hơn chỉ số cũ thì lỗi riêng
    await typeInto(ctx, curInput(a), '0');
    assert.equal(noteText(a), 'Chỉ số mới nhỏ hơn chỉ số cũ (130).');

    await typeInto(ctx, curInput(b), '5');
    assert.equal(noteText(b), 'Hộ chưa có chỉ số tháng nào trước đó: hãy nhập chỉ số cũ.');
    await typeInto(ctx, prevInput(b), '-1');
    assert.ok(noteText(b).startsWith('Chỉ số cũ phải là số'));
});

test('ô tìm và ô "chỉ hiện hộ chưa nhập" lọc bảng, số đã gõ vẫn giữ', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'A-101')), '150');

    await typeInto(ctx, ctx.page.readingSearch, 'b-2');
    assert.deepEqual(ctx.page.readingRows.children.map((tr) => tr.children[0].textContent), ['B-202']);
    await typeInto(ctx, ctx.page.readingSearch, 'hk-09');
    assert.deepEqual(ctx.page.readingRows.children.map((tr) => tr.children[0].textContent), ['E-505']);
    await typeInto(ctx, ctx.page.readingSearch, 'không có');
    assert.equal(ctx.page.readingRows.children.length, 0);
    assert.equal(ctx.page.readingEmpty.hidden, false);

    await typeInto(ctx, ctx.page.readingSearch, '');
    assert.equal(ctx.page.readingRows.children.length, 6);
    assert.equal(ctx.page.readingEmpty.hidden, true);
    ctx.page.readingPendingOnly.checked = true;
    await ctx.dispatch('change', ctx.page.readingPendingOnly);
    // Chưa nhập và chưa gõ: còn B-202 (A-101 đã gõ, F-606 bị khóa nên không tính là hộ cần nhập)
    assert.ok(ctx.page.readingRows.children.map((tr) => tr.children[0].textContent).includes('B-202'));
    assert.ok(!ctx.page.readingRows.children.map((tr) => tr.children[0].textContent).includes('A-101'));
    ctx.page.readingPendingOnly.checked = false;
    await ctx.dispatch('change', ctx.page.readingPendingOnly);
    assert.equal(curInput(rowOf(ctx.page, 'A-101')).value, '150');
});

test('bước 2 → 3: tóm tắt đúng số hộ, tổng lượng dùng và kỳ thu hộ; Trước quay về bước 2 giữ nguyên số đã gõ', async () => {
    const ctx = await open();
    const month = previousMonthIso();
    await goToStep2(ctx);
    await fillReadings(ctx);

    await ctx.dispatch('click', ctx.page.next2);

    assert.deepEqual([ctx.page.step2.hidden, ctx.page.step3.hidden], [true, false]);
    assert.deepEqual(ctx.page.stepMarks.map((m) => m.classList.contains('is-active')), [false, false, true]);
    assert.ok(ctx.page.reviewSummary.textContent.includes('2 hộ, tổng lượng dùng 60,5 kWh'));
    assert.ok(ctx.page.reviewSummary.textContent.includes(`kỳ thu hộ tháng ${nextMonthLabel(month)}`));
    assert.deepEqual(ctx.page.reviewRows.children.map((tr) => tr.children.map((td) => td.textContent)), [
        ['A-101', 'HK-05', '130', '160,5', '30,5'],
        ['B-202', 'HK-06', '50', '80', '30']
    ]);

    await ctx.dispatch('click', ctx.page.back3);
    assert.deepEqual([ctx.page.step2.hidden, ctx.page.step3.hidden], [false, true]);
    assert.equal(curInput(rowOf(ctx.page, 'A-101')).value, '160.5');
    assert.equal(prevInput(rowOf(ctx.page, 'B-202')).value, '50');
});

test('Tiếp khi chưa điền hộ nào hoặc còn hàng lỗi: báo trên trang và ở lại bước 2', async () => {
    const ctx = await open();
    await goToStep2(ctx);

    await ctx.dispatch('click', ctx.page.next2);
    assert.equal(ctx.page.alertBox.textContent, 'Hãy nhập chỉ số mới của ít nhất một hộ.');

    await typeInto(ctx, prevInput(rowOf(ctx.page, 'B-202')), '50');
    await typeInto(ctx, curInput(rowOf(ctx.page, 'B-202')), '40');
    await ctx.dispatch('click', ctx.page.next2);
    assert.ok(ctx.page.alertBox.textContent.startsWith('Căn B-202: Chỉ số mới nhỏ hơn chỉ số cũ'));
    assert.deepEqual([ctx.page.step2.hidden, ctx.page.step3.hidden], [false, true]);
});

test('Lưu: chỉ gửi các hàng đã điền, chỉ số cũ chỉ gửi cho hộ lần đầu; xong thì thông báo, xóa số đã gõ và tải lại bảng', async () => {
    const ctx = await open();
    const month = previousMonthIso();
    await goToStep2(ctx);
    await fillReadings(ctx);
    await ctx.dispatch('click', ctx.page.next2);

    await ctx.dispatch('click', ctx.page.saveButton);

    const [write] = writes(ctx.requests);
    const [year, mm] = month.split('-').map(Number);
    assert.equal(write.url, '/api/dien-nuoc/chi-so');
    assert.equal(write.init.method, 'POST');
    assert.deepEqual(bodyOf(write), {
        providerId: 1, year, month: mm,
        readings: [
            { householdId: 5, currentReading: 160.5 },
            { householdId: 6, previousReading: 50, currentReading: 80 }
        ]
    });
    assert.equal(ctx.page.alertBox.className, 'alert alert-success');
    assert.ok(ctx.page.alertBox.textContent.startsWith('Đã lưu chỉ số của 2 hộ.'));
    assert.ok(ctx.page.alertBox.textContent.includes(`kỳ thu hộ tháng ${nextMonthLabel(month)}`));
    assert.equal(ctx.lastUrl(), readingsUrl(1, month));
    assert.deepEqual([ctx.page.step2.hidden, ctx.page.step3.hidden], [false, true]);
    assert.equal(curInput(rowOf(ctx.page, 'A-101')).value, '');
    assert.equal(ctx.page.saveButton.disabled, false);
});

test('Lưu bị máy chủ từ chối: hiện nguyên văn, ở lại bước 3, giữ số đã gõ, không tải lại bảng', async () => {
    const message = 'Căn B-202: đã có chỉ số tháng 11/2026. Chưa lưu dòng nào.';
    const ctx = await open({
        override: (method, path) => (method === 'POST' && path === '/api/dien-nuoc/chi-so'
            ? jsonResponse(409, { code: 'CONFLICT', message })
            : undefined)
    });
    await goToStep2(ctx);
    await fillReadings(ctx);
    await ctx.dispatch('click', ctx.page.next2);
    const before = ctx.requests.length;

    await ctx.dispatch('click', ctx.page.saveButton);

    assert.equal(ctx.page.alertBox.textContent, message);
    assert.equal(ctx.page.alertBox.className, 'alert');
    assert.deepEqual([ctx.page.step2.hidden, ctx.page.step3.hidden], [true, false]);
    assert.equal(ctx.requests.length, before + 1);
    assert.equal(ctx.page.saveButton.disabled, false);
    await ctx.dispatch('click', ctx.page.back3);
    assert.equal(curInput(rowOf(ctx.page, 'B-202')).value, '80');
});

test('Lưu khi chỉ điền một hộ: chỉ gửi hộ đó, hộ để trống không vào lô', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'A-101')), '131');
    await ctx.dispatch('click', ctx.page.next2);
    assert.equal(ctx.page.reviewRows.children.length, 1);

    await ctx.dispatch('click', ctx.page.saveButton);

    assert.deepEqual(bodyOf(writes(ctx.requests)[0]).readings, [{ householdId: 5, currentReading: 131 }]);
    assert.ok(ctx.page.alertBox.textContent.startsWith('Đã lưu chỉ số của 1 hộ.'));
});

test('bấm Lưu hai lần khi đang gửi: chỉ gửi một lần và nút bị khóa trong lúc chờ', async () => {
    const releases = [];
    const ctx = await open({
        override: (method, path) => (method === 'POST' && path === '/api/dien-nuoc/chi-so'
            ? new Promise((resolve) => { releases.push(() => resolve(jsonResponse(200, []))); })
            : undefined)
    });
    await goToStep2(ctx);
    await fillReadings(ctx);
    await ctx.dispatch('click', ctx.page.next2);

    const first = ctx.dispatch('click', ctx.page.saveButton);
    await flush();
    assert.equal(ctx.page.saveButton.disabled, true);
    const second = ctx.dispatch('click', ctx.page.saveButton);
    await flush();
    releases.forEach((release) => release());
    await Promise.all([first, second]);

    assert.equal(writes(ctx.requests).length, 1);
    assert.equal(ctx.page.saveButton.disabled, false);
});

test('sửa chỉ số đã nhập của hộ có lịch sử: hàng thành ô nhập, Lưu gửi PUT chỉ có chỉ số mới, rồi tải lại bảng', async () => {
    const ctx = await open();
    await goToStep2(ctx);

    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);
    let row = rowOf(ctx.page, 'C-303');
    assert.equal(prevInput(row), undefined);
    assert.equal(curInput(row).value, '130');
    assert.deepEqual(noteButtons(row).map((b) => b.textContent), ['Lưu', 'Hủy']);

    await typeInto(ctx, curInput(row), '140');
    assert.equal(usageText(rowOf(ctx.page, 'C-303')), '40');
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);

    const [write] = writes(ctx.requests);
    assert.equal(write.url, '/api/dien-nuoc/chi-so/21');
    assert.equal(write.init.method, 'PUT');
    assert.deepEqual(bodyOf(write), { currentReading: 140 });
    assert.equal(ctx.page.alertBox.textContent, 'Đã sửa chỉ số của căn C-303.');
    assert.equal(ctx.lastUrl(), readingsUrl(1, previousMonthIso()));
    row = rowOf(ctx.page, 'C-303');
    assert.deepEqual(noteButtons(row).map((b) => b.textContent), ['Sửa']);
});

test('sửa chỉ số đã nhập lần đầu của hộ: gửi cả chỉ số cũ; chỉ số sai thì báo và không gửi; Hủy trả hàng về dạng chữ', async () => {
    const ctx = await open();
    await goToStep2(ctx);

    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'D-404'))[0]);
    let row = rowOf(ctx.page, 'D-404');
    assert.equal(prevInput(row).value, '10');
    assert.equal(curInput(row).value, '40');

    await typeInto(ctx, curInput(row), '5');
    assert.equal(hasError(rowOf(ctx.page, 'D-404')), true);
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'D-404'))[0]);
    assert.ok(ctx.page.alertBox.textContent.startsWith('Căn D-404: Chỉ số mới nhỏ hơn chỉ số cũ'));
    assert.equal(writes(ctx.requests).length, 0);

    await typeInto(ctx, prevInput(rowOf(ctx.page, 'D-404')), '12');
    await typeInto(ctx, curInput(rowOf(ctx.page, 'D-404')), '50');
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'D-404'))[0]);
    assert.deepEqual(bodyOf(writes(ctx.requests)[0]), { previousReading: 12, currentReading: 50 });

    // Mở sửa rồi Hủy: về dạng chữ, bỏ số đã sửa
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'C-303')), '999');
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[1]);
    row = rowOf(ctx.page, 'C-303');
    assert.equal(curInput(row), undefined);
    assert.equal(row.children[3].textContent, '130');
});

test('chỉ sửa một hàng một lúc: mở hàng khác thì hàng đang sửa trở về dạng chữ', async () => {
    const ctx = await open();
    await goToStep2(ctx);

    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'D-404'))[0]);

    assert.equal(curInput(rowOf(ctx.page, 'C-303')), undefined);
    assert.ok(curInput(rowOf(ctx.page, 'D-404')));
});

test('máy chủ từ chối việc sửa (409): hiện thông báo, giữ hàng đang sửa để người dùng quyết định', async () => {
    const message = 'Căn C-303: chỉ số tháng 11/2026 đã vào kỳ thu hộ tháng 12/2026, không sửa được.';
    const ctx = await open({
        override: (method) => (method === 'PUT' ? jsonResponse(409, { code: 'CONFLICT', message }) : undefined)
    });
    await goToStep2(ctx);
    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'C-303')), '140');

    await ctx.dispatch('click', noteButtons(rowOf(ctx.page, 'C-303'))[0]);

    assert.equal(ctx.page.alertBox.textContent, message);
    assert.equal(curInput(rowOf(ctx.page, 'C-303')).value, '140');
});

test('nhà cung cấp đã ngừng: gợi ý ghi chỉ xem, không hộ nào nhập được, nút Tiếp bị khóa', async () => {
    const data = sampleData();
    data.readings = data.readings.map((r) => ({ ...r, canChange: false, reason: 'Nhà cung cấp đã ngừng sử dụng.' }));
    const ctx = await open({ data });

    await goToStep2(ctx, { providerId: '4' });

    assert.ok(ctx.page.readingHint.textContent.includes('chỉ xem'));
    assert.equal(ctx.page.readingCount.textContent, 'Không có hộ nào nhập được chỉ số trong tháng này.');
    assert.equal(ctx.page.next2.disabled, true);
    assert.equal(curInput(rowOf(ctx.page, 'A-101')), undefined);
});

test('quay lại bước 1 rồi chọn lại đúng bảng thì giữ số đã gõ; đổi tháng thì bỏ', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'A-101')), '150');

    await ctx.dispatch('click', ctx.page.back2);
    assert.equal(ctx.page.pickForm.hidden, false);
    await goToStep2(ctx);
    assert.equal(curInput(rowOf(ctx.page, 'A-101')).value, '150');

    await ctx.dispatch('click', ctx.page.back2);
    await goToStep2(ctx, { month: monthsFromNow(-2) });
    assert.equal(curInput(rowOf(ctx.page, 'A-101')).value, '');
});

test('bảng của lần chọn cũ về sau lần chọn mới: bị bỏ qua, không đè lên bảng mới', async () => {
    const pending = [];
    const respond = fakeApi(sampleData());
    const ctx = await open({
        override: (method, path, body, url) => (path === '/api/dien-nuoc/chi-so'
            ? new Promise((resolve) => pending.push(() => resolve(respond(url, {}))))
            : undefined)
    });
    const older = monthsFromNow(-3);
    const newer = monthsFromNow(-2);

    ctx.page.pickFields.month.value = older;
    const first = ctx.dispatch('submit', ctx.page.pickForm);
    await flush();
    ctx.page.pickFields.month.value = newer;
    const second = ctx.dispatch('submit', ctx.page.pickForm);
    await flush();
    pending[1]();
    await flush();
    pending[0]();
    await Promise.all([first, second]);

    assert.ok(ctx.page.readingTitle.textContent.includes(monthLabel(newer)));
    assert.deepEqual([ctx.page.step2.hidden, ctx.page.pickForm.hidden], [false, true]);
});

test('Kế toán (không có form nhà cung cấp) vẫn nhập và lưu được chỉ số', async () => {
    const ctx = await open({ admin: false });
    await goToStep2(ctx);
    await fillReadings(ctx);
    await ctx.dispatch('click', ctx.page.next2);

    await ctx.dispatch('click', ctx.page.saveButton);

    assert.equal(writes(ctx.requests).length, 1);
    assert.equal(writes(ctx.requests)[0].url, '/api/dien-nuoc/chi-so');
    assert.ok(ctx.page.alertBox.textContent.startsWith('Đã lưu chỉ số của 2 hộ.'));
});

test('Blazor chuyển lại trang Điện nước (enhancedload): tab Chỉ số về bước 1 trên DOM mới, bấm nút chạy, không gắn trùng sự kiện', async () => {
    const ctx = await open();
    await goToStep2(ctx);
    await typeInto(ctx, curInput(rowOf(ctx.page, 'A-101')), '150');
    const second = buildPage();

    await ctx.emitEnhancedLoad({ elements: second.elements });

    assert.deepEqual([second.pickForm.hidden, second.step2.hidden, second.step3.hidden], [false, true, true]);
    assert.equal(second.pickFields.providerId.children.length, 4);
    assert.equal(second.pickFields.month.value, previousMonthIso());
    await goToStep2({ ...ctx, page: second });
    assert.equal(second.readingRows.children.length, 6);
    assert.equal(curInput(rowOf(second, 'A-101')).value, '');
    await typeInto({ ...ctx, page: second }, curInput(rowOf(second, 'A-101')), '150');
    await ctx.dispatch('click', second.next2);
    assert.deepEqual([second.step2.hidden, second.step3.hidden], [true, false]);
    for (const type of ['click', 'submit', 'change', 'input']) assert.equal(ctx.listenerCount(type), 1, type);
    assert.equal(ctx.blazorListenerCount('enhancedload'), 1);
});

test('đang tải bảng chỉ số mà người dùng đã sang trang khác: không lỗi, không ghi vào trang mới', async () => {
    let release;
    const respond = fakeApi(sampleData());
    const ctx = await open({
        override: (method, path, body, url) => (path === '/api/dien-nuoc/chi-so'
            ? new Promise((resolve) => { release = () => resolve(respond(url, {})); })
            : undefined)
    });
    const pending = ctx.dispatch('submit', ctx.page.pickForm);
    await flush();
    const other = new FakeElement('section', { id: 'otherPage' });

    await ctx.emitEnhancedLoad({ elements: [other] });
    release();
    await pending;

    assert.equal(other.children.length, 0);
    assert.equal(ctx.page.step2.hidden, true);
    assert.equal(ctx.page.readingRows.children.length, 0);
});
