// Trang Kỳ thu (wwwroot/js/billing-periods.js, PBI-039): cảnh báo sau khi lập kỳ (loại xe đang có xe gửi mà chưa có
// khoản thu) và khóa khoản thu đang bị tắt trên form lập kỳ (AC-013). Bố cục và màu sắc là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, jsonResponse, loadPage } from './dom-stub.mjs';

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
