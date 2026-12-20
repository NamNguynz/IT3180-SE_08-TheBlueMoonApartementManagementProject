// Trang Kỳ thu (wwwroot/js/billing-periods.js): cảnh báo sau khi lập kỳ (loại xe đang có xe gửi mà chưa có khoản thu) và
// khóa khoản thu đang bị tắt trên form lập kỳ (PBI-039, AC-013); kỳ thu hộ điện, nước, internet: loại kỳ, chọn hộ dùng
// internet, bảng kê bậc thang, hộ chờ chỉ số và bổ sung hộ nhập muộn (PBI-040, G6-14, G6-15, G6-18).
// Bố cục và màu sắc là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, flush, jsonResponse, loadPage } from './dom-stub.mjs';

/** Trang Kỳ thu giả: chỉ khai báo phần form lập kỳ và hai khung thông báo, phần còn lại DOM giả tự tạo. */
function buildPage() {
    const checkbox = new FakeElement('input', { value: '7', checked: true });
    const fields = Object.fromEntries(
        [['period', '2026-12'], ['chargeDate', '2026-12-17'], ['dueDate', '2026-12-31'], ['note', '']]
            .map(([name, value]) => [name, new FakeElement('input', { value })]));
    const submit = new FakeElement('button');
    const form = fakeForm('bpCreateForm', fields);
    submit.parentElement = form;
    form.reportValidity = () => true;
    form.querySelector = (selector) => (selector === '[type="submit"]' ? submit : null);
    form.querySelectorAll = (selector) => (selector.includes('feeItemIds') ? [checkbox] : []);

    const alertBox = new FakeElement('div', { id: 'bpAlert', className: 'alert', hidden: true });
    const warnings = new FakeElement('div', { id: 'bpWarnings', className: 'alert alert-warn', hidden: true });
    const dialog = new FakeElement('dialog', { id: 'bpTargetDialog', addEventListener: () => { } });
    const toggle = new FakeElement('button', { id: 'bpToggle', dataset: { action: 'toggle-create' } });
    const createSection = new FakeElement('section', { id: 'bpCreate', hidden: true });
    return { elements: [form, alertBox, warnings, dialog, toggle, createSection], form, alertBox, warnings, toggle };
}

const created = (warnings) => jsonResponse(201,
    { id: 1, year: 2026, month: 12, households: [], totalAmount: 0, warnings });

/** Nạp trang; mỗi lần gọi POST /api/ky-thu trả phản hồi kế tiếp trong danh sách. */
async function open(...postResponses) {
    const page = buildPage();
    const tools = await loadPage('billing-periods.js', {
        elements: page.elements,
        rootId: 'billingPeriods',
        respond: (url, init) => (init.method === 'POST' ? postResponses.shift() : jsonResponse(200, []))
    });
    return { page, ...tools };
}

const lines = (box) => box.children.map((line) => line.textContent);

test('lập kỳ có cảnh báo: hiện đủ từng câu cạnh thông báo thành công', async () => {
    const messages = [
        'Loại xe Xe đạp có 3 xe đang gửi nhưng chưa có khoản thu gửi xe, chưa tính phí.',
        'Loại xe Xe điện có 1 xe đang gửi nhưng chưa có khoản thu gửi xe, chưa tính phí.'
    ];
    const { page, dispatch } = await open(created(messages));

    await dispatch('submit', page.form);

    assert.match(page.alertBox.textContent, /Đã lập bảng kê/);
    assert.equal(page.warnings.hidden, false);
    assert.deepEqual(lines(page.warnings), messages);
});

test('lập kỳ không có cảnh báo: khung cảnh báo ẩn', async () => {
    const { page, dispatch } = await open(created([]));

    await dispatch('submit', page.form);

    assert.match(page.alertBox.textContent, /Đã lập bảng kê/);
    assert.equal(page.warnings.hidden, true);
    assert.deepEqual(lines(page.warnings), []);
});

test('lần lập sau bị từ chối: cảnh báo của lần trước không còn', async () => {
    const { page, dispatch } = await open(
        created(['Loại xe Xe đạp có 1 xe đang gửi nhưng chưa có khoản thu gửi xe, chưa tính phí.']),
        jsonResponse(409, { code: 'CONFLICT', message: 'Khoản thu đã được lập trong kỳ.' }));

    await dispatch('submit', page.form);
    // form.reset() của lần thành công đưa các ô về giá trị ban đầu nên gửi lại được
    await dispatch('submit', page.form);

    assert.equal(page.alertBox.textContent, 'Khoản thu đã được lập trong kỳ.');
    assert.equal(page.warnings.hidden, true);
    assert.deepEqual(lines(page.warnings), []);
});

// ===== Khoản thu đang bị tắt trên form lập kỳ =====

const fee = (id, code, calculationBasis, available) => ({
    id, code, name: code, feeType: 'BatBuoc', feeScope: 'Chung', feeCycle: 'Thang', calculationBasis,
    unit: calculationBasis === 'PhuongTien' ? 'xe' : 'hộ', rateMode: 'Chung', available,
    rates: [{ rate: 70000, effectiveFrom: '2020-01-01', effectiveTo: null }]
});

/** Mở form lập kỳ với danh sách khoản thu đã cho. Trả cả các ô tích đã dựng và các body đã gửi. */
async function openForm(items) {
    const page = buildPage();
    const posted = [];
    const tools = await loadPage('billing-periods.js', {
        elements: page.elements,
        rootId: 'billingPeriods',
        respond: (url, init) => {
            if (init.method === 'POST') {
                posted.push(JSON.parse(init.body));
                return created([]);
            }
            return jsonResponse(200, url === '/api/khoan-thu' ? items : []);
        }
    });
    await tools.dispatch('click', page.toggle);
    const boxes = tools.created.filter((e) => e.name === 'feeItemIds');
    page.form.querySelectorAll = (selector) => (selector.includes('feeItemIds') ? boxes.filter((b) => b.checked) : []);
    const textOf = (box) => box.parentElement.children[1].textContent;
    return { page, boxes, posted, textOf, ...tools };
}

test('khoản đang bị tắt: ô tích bị khóa, không chọn sẵn, ghi rõ lý do; khoản khác giữ nguyên', async () => {
    const { boxes, textOf } = await openForm([
        fee(1, 'GUIXE_XEMAY', 'PhuongTien', false), fee(2, 'PHI_HO', 'Ho', true)
    ]);

    assert.deepEqual(boxes.map((b) => [b.disabled, b.checked]), [[true, false], [false, true]]);
    assert.match(textOf(boxes[0]), /Tính năng không khả dụng/);
    assert.doesNotMatch(textOf(boxes[1]), /không khả dụng/);
});

test('bật cờ: phí gửi xe được chọn sẵn như khoản hàng tháng khác', async () => {
    const { boxes, textOf } = await openForm([fee(1, 'GUIXE_XEMAY', 'PhuongTien', true)]);

    assert.deepEqual([boxes[0].disabled, boxes[0].checked], [false, true]);
    assert.doesNotMatch(textOf(boxes[0]), /không khả dụng/);
});

test('lập kỳ không gửi khoản đang bị tắt', async () => {
    const { page, posted, dispatch } = await openForm([
        fee(1, 'GUIXE_XEMAY', 'PhuongTien', false), fee(2, 'PHI_HO', 'Ho', true)
    ]);

    await dispatch('submit', page.form);

    assert.deepEqual(posted.map((body) => body.feeItemIds), [[2]]);
});

// ===== Kỳ thu hộ: loại kỳ, chọn hộ dùng internet, bảng kê, hộ chờ chỉ số =====

/** Trang đầy đủ hơn: có ô Loại kỳ, pop-up chọn hộ có nút Xác nhận, các khung đọc kết quả. */
function buildKindPage() {
    const fields = Object.fromEntries(
        [['kind', 'PhiChungCu'], ['period', '2026-12'], ['chargeDate', '2026-12-17'], ['dueDate', '2026-12-31'], ['note', '']]
            .map(([name, value]) => [name, new FakeElement(name === 'kind' ? 'select' : 'input', { name, value })]));
    const submit = new FakeElement('button');
    const form = fakeForm('bpCreateForm', fields);
    submit.parentElement = form;
    Object.values(fields).forEach((field) => { field.form = form; });
    form.reportValidity = () => true;
    form.querySelector = (selector) => (selector === '[type="submit"]' ? submit : null);

    const named = (tag, id, props = {}) => new FakeElement(tag, { id, ...props });
    const dialog = named('dialog', 'bpTargetDialog', {
        addEventListener: () => { },
        showModal() { this.open = true; },
        close() { this.open = false; }
    });
    const confirm = new FakeElement('button', { dataset: { action: 'confirm-targets' } });
    const parts = {
        form, fields, submit, dialog, confirm,
        alertBox: named('div', 'bpAlert', { className: 'alert', hidden: true }),
        warnings: named('div', 'bpWarnings', { className: 'alert alert-warn', hidden: true }),
        toggle: new FakeElement('button', { dataset: { action: 'toggle-create' } }),
        hint: named('p', 'bpKindHint', { hidden: true }),
        legend: named('legend', 'bpFeeLegend'),
        options: named('div', 'bpFeeItemOptions'),
        periods: named('tbody', 'bpPeriods'),
        targetList: named('div', 'bpTargetList'),
        targetTitle: named('h2', 'bpTargetTitle'),
        targetHelp: named('p', 'bpTargetHelp'),
        detailTitle: named('h2', 'bpDetailTitle'),
        detailMeta: named('p', 'bpDetailMeta'),
        items: named('tbody', 'bpItems'),
        bills: named('tbody', 'bpBills'),
        pending: named('div', 'bpPending', { hidden: true }),
        pendingTitle: named('strong', 'bpPendingTitle'),
        pendingRows: named('div', 'bpPendingRows'),
        supplement: named('button', 'bpSupplement', { dataset: { action: 'supplement' } })
    };
    parts.elements = [form, parts.alertBox, parts.warnings, dialog, confirm, parts.toggle, parts.hint, parts.legend, parts.options,
        parts.periods, parts.targetList, parts.targetTitle, parts.targetHelp, parts.detailTitle, parts.detailMeta, parts.items,
        parts.bills, parts.pending, parts.pendingTitle, parts.pendingRows, parts.supplement,
        named('section', 'bpCreate', { hidden: true }), named('section', 'bpDetail', { hidden: true })];
    return parts;
}

const periodRow = (id, kind, month = 12) => ({
    id, year: 2026, month, kind, chargeDate: '2026-12-01', dueDate: '2026-12-31', itemCount: 1, householdCount: 3,
    totalAmount: 600000, createdBy: 'ketoan', createdAt: '2026-12-01T01:00:00Z'
});

const commonFee = { id: 1, code: 'PHI_QL', name: 'Phí quản lý', feeType: 'BatBuoc', feeScope: 'Chung', feeCycle: 'Thang',
    calculationBasis: 'Ho', unit: 'hộ', rateMode: 'Chung', available: true, rates: [{ rate: 7000, effectiveFrom: '2020-01-01', effectiveTo: null }] };
const powerFee = { id: 2, code: 'DIEN', name: 'Tiền điện', feeType: 'ThuHo', feeScope: 'Chung', feeCycle: 'Thang',
    calculationBasis: 'ChiSo', unit: 'kWh', rateMode: 'BacThang', available: true, serviceProviderName: 'EVN', rates: [] };
const netFee = { id: 3, code: 'NET', name: 'Internet', feeType: 'ThuHo', feeScope: 'Chung', feeCycle: 'Thang',
    calculationBasis: 'Ho', unit: 'gói', rateMode: 'Chung', available: true, serviceProviderName: 'FPT', rates: [] };
const households = [1, 2, 3].map((n) => ({ householdId: n, householdNumber: `HK-${n}`, apartmentCode: `A-10${n}`, apartmentId: n }));

/**
 * Mở trang với dữ liệu giả. posted: mọi body POST /api/ky-thu; supplements: số lần gọi bổ sung.
 * supplementResponse: hàm trả phản hồi cho POST bổ sung (mặc định thành công với kỳ đã hết hộ chờ).
 */
async function openKinds({ fees = [commonFee, powerFee, netFee], periods = [], details = {}, supplementResponse, confirm } = {}) {
    const page = buildKindPage();
    const posted = [];
    const calls = { supplements: 0, periodLoads: 0 };
    const tools = await loadPage('billing-periods.js', {
        elements: page.elements,
        rootId: 'billingPeriods',
        confirm,
        respond: (url, init) => {
            if (url === '/api/ky-thu' && init.method === 'POST') {
                const body = JSON.parse(init.body);
                posted.push(body);
                return jsonResponse(201, { id: 1, year: body.year, month: body.month, kind: body.kind, households: [], totalAmount: 0, warnings: [] });
            }
            const supplement = /^\/api\/ky-thu\/(\d+)\/bo-sung$/.exec(url);
            if (supplement) {
                calls.supplements++;
                return supplementResponse ? supplementResponse(Number(supplement[1])) : jsonResponse(200, details[Number(supplement[1])]);
            }
            const detail = /^\/api\/ky-thu\/(\d+)$/.exec(url);
            if (detail) return jsonResponse(200, details[Number(detail[1])]);
            if (url === '/api/ky-thu') {
                calls.periodLoads++;
                return jsonResponse(200, periods);
            }
            if (url === '/api/khoan-thu') return typeof fees === 'function' ? fees() : jsonResponse(200, fees);
            if (url === '/api/ky-thu/ho-gia-dinh') return jsonResponse(200, households);
            return jsonResponse(200, []);
        }
    });
    const boxes = () => page.options.children.map((row) => row.children[0].children[0]);
    page.form.querySelectorAll = (selector) => (selector.includes('feeItemIds') ? boxes().filter((box) => box.checked) : []);
    return { page, posted, calls, boxes, ...tools };
}

/** Mở form lập kỳ rồi chọn loại kỳ. */
async function openFormOfKind(kind, options) {
    const ctx = await openKinds(options);
    await ctx.dispatch('click', ctx.page.toggle);
    if (kind !== 'PhiChungCu') await chooseKind(ctx, kind);
    return ctx;
}

async function chooseKind(ctx, kind) {
    ctx.page.fields.kind.value = kind;
    await ctx.dispatch('change', ctx.page.fields.kind);
}

/** Tích hoặc bỏ tích ô của khoản thứ index trên form (trình duyệt thật tự gắn ô vào form). */
const toggleFee = async (ctx, index, checked) => {
    const box = ctx.boxes()[index];
    box.form = ctx.page.form;
    box.checked = checked;
    await ctx.dispatch('change', box);
};

const codesOnForm = (ctx) => ctx.boxes().map((box) => Number(box.value));
const summaryOf = (ctx, feeItemId) => ctx.page.options.children
    .map((row) => row.children.find((child) => String(child.dataset?.feeItemId) === feeItemId))
    .find(Boolean);

test('danh sách kỳ: kỳ phí chung cư và kỳ thu hộ cùng tháng mang tên khác nhau', async () => {
    const { page } = await openKinds({
        periods: [periodRow(2, 'ThuHo'), periodRow(1, 'PhiChungCu'), { ...periodRow(3, undefined, 11), kind: undefined }]
    });

    assert.deepEqual(page.periods.children.map((row) => row.children[0].textContent),
        ['Thu hộ 12/2026', 'Phí chung cư 12/2026', 'Phí chung cư 11/2026']);
});

test('ô Loại kỳ: mặc định Phí chung cư chỉ hiện khoản bắt buộc; chọn Thu hộ chỉ hiện điện, nước, internet', async () => {
    const ctx = await openFormOfKind('PhiChungCu');
    assert.deepEqual(codesOnForm(ctx), [1]);
    assert.equal(ctx.page.hint.hidden, true);

    await chooseKind(ctx, 'ThuHo');
    assert.deepEqual(codesOnForm(ctx), [2, 3]);
    assert.deepEqual(ctx.boxes().map((box) => box.checked), [true, true]);
    assert.match(ctx.page.legend.textContent, /thu hộ/);
    assert.match(ctx.page.options.children[0].children[0].children[1].textContent, /EVN/);

    await chooseKind(ctx, 'PhiChungCu');
    assert.deepEqual(codesOnForm(ctx), [1]);
    assert.equal(ctx.page.hint.hidden, true);
});

test('kỳ thu hộ: câu giải thích nêu tháng chỉ số M − 1, đổi tháng thì đổi theo, tháng 1 lùi về tháng 12 năm trước', async () => {
    const ctx = await openFormOfKind('ThuHo');
    ctx.page.fields.period.value = '2026-12';
    await ctx.dispatch('change', ctx.page.fields.period);
    assert.equal(ctx.page.hint.hidden, false);
    assert.match(ctx.page.hint.textContent, /Kỳ thu hộ 12\/2026 dùng chỉ số điện, nước của tháng 11\/2026/);

    ctx.page.fields.period.value = '2027-01';
    await ctx.dispatch('change', ctx.page.fields.period);
    assert.match(ctx.page.hint.textContent, /Kỳ thu hộ 01\/2027 dùng chỉ số điện, nước của tháng 12\/2026/);
});

test('lập kỳ gửi đúng loại kỳ; kỳ thu hộ không gửi cách đặt giá', async () => {
    const common = await openFormOfKind('PhiChungCu');
    await common.dispatch('submit', common.page.form);
    assert.equal(common.posted[0].kind, 'PhiChungCu');
    assert.deepEqual(common.posted[0].feeItemIds, [1]);

    const utility = await openFormOfKind('ThuHo');
    await utility.dispatch('submit', utility.page.form);
    assert.equal(utility.posted[0].kind, 'ThuHo');
    assert.deepEqual(utility.posted[0].feeItemIds, [2, 3]);
    assert.deepEqual(utility.posted[0].rateChoices, []);
    // Thông báo sau khi lập gọi đúng tên kỳ vừa lập
    assert.match(common.page.alertBox.textContent, /^Đã lập bảng kê phí chung cư \d{2}\/\d{4}: 0 hộ/);
    assert.match(utility.page.alertBox.textContent, /^Đã lập bảng kê thu hộ \d{2}\/\d{4}: 0 hộ/);
});

test('đổi loại kỳ liên tục: phản hồi lỗi của lần tải cũ đến muộn không hiện thông báo lỗi và không đè danh sách mới', async () => {
    const releases = [];
    let calls = 0;
    const ctx = await openKinds({
        fees: () => {
            calls++;
            // Lần tải thứ hai (vừa đổi sang Thu hộ) bị chậm rồi lỗi; lần thứ ba (đổi về Phí chung cư) trả ngay
            return calls === 2
                ? new Promise((resolve) => releases.push(() => resolve(jsonResponse(500, { message: 'Máy chủ lỗi.' }))))
                : jsonResponse(200, [commonFee, powerFee, netFee]);
        }
    });
    await ctx.dispatch('click', ctx.page.toggle);

    ctx.page.fields.kind.value = 'ThuHo';
    const slow = ctx.dispatch('change', ctx.page.fields.kind);
    await flush();
    await chooseKind(ctx, 'PhiChungCu');
    releases.forEach((release) => release());
    await slow;
    await flush();

    assert.deepEqual(codesOnForm(ctx), [1]);
    assert.equal(ctx.page.alertBox.hidden, true);
});

test('đổi loại kỳ rồi quay lại: hộ internet đã chọn trước đó bị bỏ, lại thu mọi hộ', async () => {
    const ctx = await openFormOfKind('ThuHo');
    const boxes = await openInternetDialog(ctx);
    boxes[0].checked = false;
    await ctx.dispatch('change', boxes[0]);
    await ctx.dispatch('click', ctx.page.confirm);
    assert.match(summaryOf(ctx, '3').children[0].textContent, /miễn 1 hộ/);

    await chooseKind(ctx, 'PhiChungCu');
    await chooseKind(ctx, 'ThuHo');

    assert.match(summaryOf(ctx, '3').children[0].textContent, /Thu mọi hộ/);
    await ctx.dispatch('submit', ctx.page.form);
    assert.deepEqual(ctx.posted[0].targetedFeeItems, []);
});

test('internet: mặc định thu mọi hộ, không gửi danh sách hộ', async () => {
    const ctx = await openFormOfKind('ThuHo');

    assert.equal(summaryOf(ctx, '3').hidden, false);
    assert.match(summaryOf(ctx, '3').children[0].textContent, /Thu mọi hộ/);
    assert.equal(summaryOf(ctx, '3').children[1].textContent, 'Chọn hộ dùng internet');
    assert.equal(summaryOf(ctx, '2'), undefined);

    await ctx.dispatch('submit', ctx.page.form);

    assert.deepEqual(ctx.posted[0].targetedFeeItems, []);
});

/** Mở pop-up chọn hộ dùng internet và trả các ô tích của từng hộ. */
async function openInternetDialog(ctx) {
    await ctx.dispatch('click', summaryOf(ctx, '3').children[1]);
    return ctx.page.targetList.children.map((label) => label.children[0]);
}

test('internet: pop-up chọn sẵn mọi hộ, bỏ chọn một hộ thì gửi danh sách các hộ còn dùng và ghi hộ được miễn', async () => {
    const ctx = await openFormOfKind('ThuHo');

    const boxes = await openInternetDialog(ctx);
    assert.equal(ctx.page.dialog.open, true);
    assert.match(ctx.page.targetTitle.textContent, /Chọn hộ dùng internet/);
    assert.match(ctx.page.targetHelp.textContent, /được miễn/);
    assert.deepEqual(boxes.map((box) => box.checked), [true, true, true]);

    boxes[1].checked = false;
    await ctx.dispatch('change', boxes[1]);
    await ctx.dispatch('click', ctx.page.confirm);

    assert.equal(ctx.page.dialog.open, false);
    assert.match(summaryOf(ctx, '3').children[0].textContent, /Thu 2 hộ dùng internet; miễn 1 hộ: A-102/);

    await ctx.dispatch('submit', ctx.page.form);
    assert.deepEqual(ctx.posted[0].targetedFeeItems, [{ feeItemId: 3, householdIds: [1, 3] }]);
});

test('internet: chọn lại đủ mọi hộ thì không gửi danh sách (thu mọi hộ)', async () => {
    const ctx = await openFormOfKind('ThuHo');
    const boxes = await openInternetDialog(ctx);
    boxes[0].checked = false;
    await ctx.dispatch('change', boxes[0]);
    await ctx.dispatch('click', ctx.page.confirm);
    assert.match(summaryOf(ctx, '3').children[0].textContent, /miễn 1 hộ/);

    const again = await openInternetDialog(ctx);
    assert.deepEqual(again.map((box) => box.checked), [false, true, true]);
    again[0].checked = true;
    await ctx.dispatch('change', again[0]);
    await ctx.dispatch('click', ctx.page.confirm);

    assert.match(summaryOf(ctx, '3').children[0].textContent, /Thu mọi hộ/);
    await ctx.dispatch('submit', ctx.page.form);
    assert.deepEqual(ctx.posted[0].targetedFeeItems, []);
});

test('internet: bỏ chọn hết hộ thì không xác nhận được, hủy pop-up thì giữ lựa chọn cũ', async () => {
    const ctx = await openFormOfKind('ThuHo');
    const boxes = await openInternetDialog(ctx);
    for (const box of boxes) {
        box.checked = false;
        await ctx.dispatch('change', box);
    }

    assert.equal(ctx.page.confirm.disabled, true);
    assert.equal(ctx.page.dialog.open, true);

    // Hủy: khoản internet vẫn được tích và vẫn thu mọi hộ
    const cancel = new FakeElement('button', { dataset: { action: 'cancel-targets' } });
    ctx.page.targetTitle.appendChild(cancel);
    await ctx.dispatch('click', cancel);
    assert.equal(ctx.page.dialog.open, false);
    assert.equal(ctx.boxes()[1].checked, true);
    await ctx.dispatch('submit', ctx.page.form);
    assert.deepEqual(ctx.posted[0].targetedFeeItems, []);
});

test('internet: bỏ tích khoản thì dòng chọn hộ ẩn và không gửi danh sách', async () => {
    const ctx = await openFormOfKind('ThuHo');
    const boxes = await openInternetDialog(ctx);
    boxes[2].checked = false;
    await ctx.dispatch('change', boxes[2]);
    await ctx.dispatch('click', ctx.page.confirm);

    await toggleFee(ctx, 1, false);

    assert.equal(summaryOf(ctx, '3').hidden, true);
    await ctx.dispatch('submit', ctx.page.form);
    assert.deepEqual(ctx.posted[0].feeItemIds, [2]);
    assert.deepEqual(ctx.posted[0].targetedFeeItems, []);
});

// ----- Bảng kê của kỳ thu hộ -----

const utilityDetail = (pendingReadings = []) => ({
    id: 2, year: 2026, month: 12, kind: 'ThuHo', consumptionYear: 2026, consumptionMonth: 11,
    chargeDate: '2026-12-01', dueDate: '2026-12-31', note: null, createdBy: 'ketoan', createdAt: '2026-12-01T01:00:00Z',
    totalAmount: 549000,
    items: [
        { feeItemId: 2, code: 'DIEN', name: 'Tiền điện', feeCycle: 'Thang', calculationBasis: 'ChiSo', unit: 'kWh', rateMode: 'BacThang',
            rate: null, rateEffectiveFrom: null, typeRates: [], totalAmount: 549000,
            tiers: [{ fromQty: 0, toQty: 50, rate: 2000 }, { fromQty: 50, toQty: 100, rate: 2500 }, { fromQty: 100, toQty: null, rate: 3000 }] }
    ],
    households: [
        { householdId: 1, householdNumber: 'HK-1', apartmentCode: 'A-101', building: 'T1', totalAmount: 285000,
            lines: [{ feeItemId: 2, quantity: 120, rate: 2375, amount: 285000, rateSource: 'BacThang' }] },
        { householdId: 2, householdNumber: 'HK-2', apartmentCode: 'A-102', building: 'T1', totalAmount: 264000,
            lines: [{ feeItemId: 2, quantity: 120, rate: 2200, amount: 264000, rateSource: 'GiaRieng' }] }
    ],
    pendingReadings
});

const household = (id) => ({ householdId: id, householdNumber: `HK-${id}`, apartmentCode: `A-10${id}` });
const pendingOf = (code, missing, ready) => ({ feeItemId: code === 'DIEN' ? 2 : 4, code, providerName: code === 'DIEN' ? 'EVN' : 'Cấp nước',
    missing: missing.map(household), ready: ready.map(household) });

const viewPeriod = async (ctx, id) => {
    const button = new FakeElement('button', { dataset: { action: 'view-period', id: String(id) } });
    ctx.page.periods.appendChild(button);
    await ctx.dispatch('click', button);
};

test('bảng kê kỳ thu hộ: tháng chỉ số, các bậc đã áp dụng và cách tính của từng ô tiền', async () => {
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')], details: { 2: utilityDetail() } });

    await viewPeriod(ctx, 2);

    assert.equal(ctx.page.detailTitle.textContent, 'Bảng kê phải thu thu hộ 12/2026');
    assert.match(ctx.page.detailMeta.textContent, /^Chỉ số tháng 11\/2026 · Ngày tính phí 01\/12\/2026/);
    const [, name, , basis, mode, rate, from] = ctx.page.items.children[0].children.map((cell) => cell.textContent);
    assert.deepEqual([name, basis, mode, rate, from],
        ['Tiền điện', 'Chỉ số (kWh)', 'Bậc thang', '0–50: 2.000 · 50–100: 2.500 · trên 100: 3.000', '—']);
    const titles = ctx.page.bills.children.map((row) => row.children[3].title);
    assert.equal(titles[0], '120 kWh, đơn giá bình quân 2.375 đ (tính theo các bậc)');
    assert.equal(titles[1], '120 kWh × 2.200 đ (giá riêng của căn)');
});

test('bảng kê kỳ phí chung cư: giữ cách hiện cũ, tên có loại kỳ, không có khung chờ chỉ số', async () => {
    const detail = { ...utilityDetail(), id: 1, kind: 'PhiChungCu', consumptionYear: null, consumptionMonth: null, pendingReadings: [],
        items: [{ feeItemId: 1, code: 'PHI_QL', name: 'Phí quản lý', feeCycle: 'Thang', calculationBasis: 'Ho', unit: 'hộ', rateMode: 'Chung',
            rate: 7000, rateEffectiveFrom: '2020-01-01', typeRates: [], tiers: [], totalAmount: 14000 }],
        households: [{ householdId: 1, householdNumber: 'HK-1', apartmentCode: 'A-101', building: 'T1', totalAmount: 7000,
            lines: [{ feeItemId: 1, quantity: 1, rate: 7000, amount: 7000, rateSource: 'Chung' }] }] };
    const ctx = await openKinds({ periods: [periodRow(1, 'PhiChungCu')], details: { 1: detail } });

    await viewPeriod(ctx, 1);

    assert.equal(ctx.page.detailTitle.textContent, 'Bảng kê phải thu phí chung cư 12/2026');
    assert.doesNotMatch(ctx.page.detailMeta.textContent, /Chỉ số tháng/);
    assert.equal(ctx.page.pending.hidden, true);
    const cells = ctx.page.items.children[0].children.map((cell) => cell.textContent);
    assert.deepEqual([cells[4], cells[5], cells[6]], ['Chung', '7.000', '01/01/2020']);
    assert.equal(ctx.page.bills.children[0].children[3].title, '1 hộ × 7.000 đ');
});

// ----- Hộ chờ chỉ số và bổ sung -----

test('hộ chờ chỉ số: khung ghi hộ chưa có chỉ số và hộ chờ bổ sung; nút đếm số hộ khác nhau', async () => {
    const detail = utilityDetail([pendingOf('DIEN', [4, 5], [6, 7]), pendingOf('NUOC', [], [6])]);
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')], details: { 2: detail } });

    await viewPeriod(ctx, 2);

    assert.equal(ctx.page.pending.hidden, false);
    assert.equal(ctx.page.pendingTitle.textContent, 'Hộ chờ chỉ số tháng 11/2026');
    assert.deepEqual(ctx.page.pendingRows.children.map((row) => row.textContent), [
        'DIEN · EVN: 2 hộ chưa có chỉ số (A-104, A-105); 2 hộ đã có chỉ số, chờ bổ sung (A-106, A-107).',
        'NUOC · Cấp nước: 1 hộ đã có chỉ số, chờ bổ sung (A-106).'
    ]);
    // Hộ 6 có ở cả hai khoản nhưng chỉ tính một hộ
    assert.equal(ctx.page.supplement.textContent, 'Bổ sung (2 hộ)');
    assert.equal(ctx.page.supplement.disabled, false);
});

test('hộ chờ chỉ số: chỉ có hộ chưa nhập thì hiện khung nhưng nút Bổ sung bị khóa và bấm không gửi gì', async () => {
    const detail = utilityDetail([pendingOf('DIEN', [4, 5, 6, 7, 8, 9, 10], [])]);
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')], details: { 2: detail } });

    await viewPeriod(ctx, 2);

    assert.equal(ctx.page.pending.hidden, false);
    assert.equal(ctx.page.pendingRows.children[0].textContent,
        'DIEN · EVN: 7 hộ chưa có chỉ số (A-104, A-105, A-106, A-107, A-108, …).');
    assert.equal(ctx.page.supplement.textContent, 'Bổ sung (0 hộ)');
    assert.equal(ctx.page.supplement.disabled, true);
    await ctx.dispatch('click', ctx.page.supplement);
    assert.equal(ctx.calls.supplements, 0);
});

test('Bổ sung: hỏi xác nhận, gọi API một lần, vẽ lại bảng kê, tải lại danh sách kỳ và báo kết quả', async () => {
    const before = utilityDetail([pendingOf('DIEN', [], [6, 7])]);
    const after = { ...utilityDetail([]), totalAmount: 700000 };
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')], details: { 2: before }, supplementResponse: () => jsonResponse(200, after) });
    await viewPeriod(ctx, 2);
    const loadsBefore = ctx.calls.periodLoads;

    await ctx.dispatch('click', ctx.page.supplement);

    assert.equal(ctx.confirms.length, 1);
    assert.match(ctx.confirms[0], /Bổ sung 2 hộ đã có chỉ số vào Thu hộ 12\/2026/);
    assert.equal(ctx.calls.supplements, 1);
    assert.equal(ctx.calls.periodLoads, loadsBefore + 1);
    assert.equal(ctx.page.pending.hidden, true);
    assert.equal(ctx.page.alertBox.textContent, 'Đã bổ sung hộ nhập chỉ số muộn vào Thu hộ 12/2026: 2 hộ.');
    assert.equal(ctx.page.alertBox.classList.contains('alert-success'), true);
});

test('Bổ sung: không đồng ý ở hộp xác nhận thì không gửi gì', async () => {
    const detail = utilityDetail([pendingOf('DIEN', [], [6])]);
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')], details: { 2: detail }, confirm: () => false });
    await viewPeriod(ctx, 2);

    await ctx.dispatch('click', ctx.page.supplement);

    assert.equal(ctx.confirms.length, 1);
    assert.equal(ctx.calls.supplements, 0);
    assert.equal(ctx.page.supplement.disabled, false);
});

test('Bổ sung: bấm hai lần liên tiếp chỉ gửi một lần và nút bị khóa trong lúc chờ', async () => {
    const detail = utilityDetail([pendingOf('DIEN', [], [6])]);
    const releases = [];
    const ctx = await openKinds({
        periods: [periodRow(2, 'ThuHo')], details: { 2: detail },
        supplementResponse: () => new Promise((resolve) => releases.push(() => resolve(jsonResponse(200, utilityDetail([])))))
    });
    await viewPeriod(ctx, 2);

    const first = ctx.dispatch('click', ctx.page.supplement);
    await flush();
    assert.equal(ctx.page.supplement.disabled, true);
    const second = ctx.dispatch('click', ctx.page.supplement);
    await flush();
    releases.forEach((release) => release());
    await Promise.all([first, second]);

    assert.equal(ctx.calls.supplements, 1);
    assert.equal(ctx.confirms.length, 1);
});

test('Bổ sung bị từ chối: hiện lời của máy chủ, giữ nguyên bảng kê và mở lại nút để thử lại', async () => {
    const detail = utilityDetail([pendingOf('DIEN', [], [6])]);
    const ctx = await openKinds({
        periods: [periodRow(2, 'ThuHo')], details: { 2: detail },
        supplementResponse: () => jsonResponse(400, { code: 'INVALID', message: 'Không có hộ nào cần bổ sung.' })
    });
    await viewPeriod(ctx, 2);

    await ctx.dispatch('click', ctx.page.supplement);

    assert.equal(ctx.page.alertBox.textContent, 'Không có hộ nào cần bổ sung.');
    assert.equal(ctx.page.pending.hidden, false);
    assert.equal(ctx.page.supplement.disabled, false);
    assert.equal(ctx.page.supplement.textContent, 'Bổ sung (1 hộ)');
});

test('Bổ sung xong khi người dùng đã xem kỳ khác: không đè bảng kê đang xem', async () => {
    const releases = [];
    const common = { ...utilityDetail(), id: 1, kind: 'PhiChungCu', consumptionYear: null, consumptionMonth: null, pendingReadings: [] };
    const ctx = await openKinds({
        periods: [periodRow(2, 'ThuHo'), periodRow(1, 'PhiChungCu')],
        details: { 2: utilityDetail([pendingOf('DIEN', [], [6])]), 1: common },
        supplementResponse: () => new Promise((resolve) => releases.push(() => resolve(jsonResponse(200, utilityDetail([])))))
    });
    await viewPeriod(ctx, 2);

    const supplementing = ctx.dispatch('click', ctx.page.supplement);
    await flush();
    await viewPeriod(ctx, 1);
    releases.forEach((release) => release());
    await supplementing;

    assert.equal(ctx.page.detailTitle.textContent, 'Bảng kê phải thu phí chung cư 12/2026');
    assert.equal(ctx.page.pending.hidden, true);
});

test('Blazor chuyển lại trang Kỳ thu (enhancedload): DOM mới được nạp lại danh sách kỳ có tên theo loại, không gắn trùng sự kiện', async () => {
    const ctx = await openKinds({ periods: [periodRow(2, 'ThuHo')] });
    const clicks = ctx.listenerCount('click');
    const submits = ctx.listenerCount('submit');

    const next = buildKindPage();
    await ctx.emitEnhancedLoad({ elements: next.elements, rootId: 'billingPeriods' });

    assert.deepEqual(next.periods.children.map((row) => row.children[0].textContent), ['Thu hộ 12/2026']);
    assert.deepEqual([ctx.listenerCount('click'), ctx.listenerCount('submit')], [clicks, submits]);
    assert.equal(ctx.blazorListenerCount('enhancedload'), 1);

    // Sang trang khác (không có phần tử của trang Kỳ thu): không gọi API
    const requests = ctx.requests.length;
    await ctx.emitEnhancedLoad({ elements: [] });
    assert.equal(ctx.requests.length, requests);
});
