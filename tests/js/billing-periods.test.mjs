// Phần cảnh báo sau khi lập kỳ của trang Kỳ thu (wwwroot/js/billing-periods.js, PBI-039): loại xe đang có xe gửi mà
// chưa có khoản thu phải được báo cho người lập. Bố cục và màu khung cảnh báo là bước chạy tay.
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
    return { elements: [form, alertBox, warnings, dialog], form, alertBox, warnings };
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
