// Tên kỳ thu theo loại ở các trang thu tiền, công nợ, báo cáo công nợ và cổng cư dân (PBI-040, G6-14):
// kỳ phí chung cư và kỳ thu hộ cùng tháng là hai kỳ khác nhau nên người dùng phải phân biệt được ở mọi chỗ chọn và hiện kỳ.
// Cổng cư dân còn ghi chú đơn giá bình quân của bậc thang và giá riêng của căn. Bố cục và màu sắc là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, fakeSelect, jsonResponse, loadPage } from './dom-stub.mjs';

const named = (tag, id, props = {}) => new FakeElement(tag, { id, ...props });
const texts = (element) => element.children.map((child) => child.textContent);

const periods = [
    { id: 2, year: 2026, month: 12, kind: 'ThuHo', dueDate: '2026-12-31' },
    { id: 1, year: 2026, month: 12, kind: 'PhiChungCu', dueDate: '2026-12-31' },
    { id: 0, year: 2026, month: 11, dueDate: '2026-11-30' }
];
const expectedNames = ['Thu hộ 12/2026', 'Phí chung cư 12/2026', 'Phí chung cư 11/2026'];

// ===== Thu tiền =====

test('thu tiền: ô chọn kỳ và hộp thoại ghi nhận gọi kỳ theo loại', async () => {
    const amount = new FakeElement('input', { name: 'amount', value: '' });
    const proof = new FakeElement('input', { name: 'proofImage', files: [], setCustomValidity() { } });
    const form = fakeForm('pmForm', {
        amount, proofImage: proof,
        paidAt: new FakeElement('input', { name: 'paidAt' }),
        method: new FakeElement('select', { name: 'method', value: 'TienMat' }),
        reference: new FakeElement('input', { name: 'reference' })
    });
    form.querySelectorAll = () => [];
    const select = named('select', 'pmPeriod', { value: '2' });
    const households = named('tbody', 'pmHouseholds');
    const dialogPeriod = named('p', 'pmDialogPeriod');
    const collection = {
        billingPeriodId: 2, year: 2026, month: 12, kind: 'ThuHo', dueDate: '2026-12-31', amountDue: 285000, amountPaid: 0, remaining: 285000,
        households: [{ householdId: 5, householdNumber: 'HK-5', apartmentCode: 'A-105', building: 'T1', amountDue: 285000, amountPaid: 0,
            remaining: 285000, status: 'ChuaNop', paymentCount: 0 }]
    };
    const bill = { ...collection, householdId: 5, householdNumber: 'HK-5', apartmentCode: 'A-105', building: 'T1',
        lines: [{ code: 'DIEN', name: 'Tiền điện', amount: 285000 }], payments: [] };
    const { dispatch } = await loadPage('payments.js', {
        elements: [form, select, households, dialogPeriod,
            fakeSelect({ id: 'pmStatusLabels' }, [['ChuaNop', 'Chưa nộp']]), fakeSelect({ id: 'pmMethodLabels' }, [['TienMat', 'Tiền mặt']])],
        rootId: 'payments',
        respond: (url) => {
            if (url === '/api/ky-thu') return jsonResponse(200, periods);
            if (url === '/api/thu-tien/ky-thu/2') return jsonResponse(200, collection);
            if (url === '/api/thu-tien/ky-thu/2/ho/5') return jsonResponse(200, bill);
            return jsonResponse(200, []);
        }
    });

    assert.deepEqual(texts(select).map((text) => text.split(' · ')[0]), expectedNames);

    await dispatch('click', households.children[0].children[7].children[0]);

    assert.equal(dialogPeriod.textContent, 'Thu hộ 12/2026 · hạn nộp 31/12/2026');
});

// ===== Công nợ =====

const debtRow = (kind) => ({
    billingPeriodId: kind === 'ThuHo' ? 2 : 1, year: 2026, month: 12, kind, dueDate: '2026-12-31', householdId: 5, householdNumber: 'HK-5',
    apartmentCode: 'A-105', building: 'T1', amountDue: 285000, amountPaid: 0, remaining: 285000, status: 'ChuaNop', isOverdue: false,
    daysOverdue: 0, lastRemindedAt: null, reminderCount: 0
});

async function openDebts(kinds) {
    const period = fakeSelect({ id: 'dbPeriod' }, [['', 'Tất cả kỳ']]);
    const remind = fakeForm('dbRemindForm', { channel: new FakeElement('select', { name: 'channel', value: 'TrucTiep' }),
        note: new FakeElement('input', { name: 'note' }) });
    const parts = {
        period, rows: named('tbody', 'dbRows'), notices: named('div', 'dbNotices'), historyTitle: named('h2', 'dbHistoryTitle'),
        openRemind: new FakeElement('button', { dataset: { action: 'open-remind' } })
    };
    const tools = await loadPage('debts.js', {
        elements: [period, parts.rows, parts.notices, parts.historyTitle, parts.openRemind, remind,
            fakeSelect({ id: 'dbStatusLabels' }, [['ChuaNop', 'Chưa nộp']]), fakeSelect({ id: 'dbChannelLabels' }, [['TrucTiep', 'Trực tiếp']])],
        rootId: 'debts',
        respond: (url) => {
            if (url === '/api/ky-thu') return jsonResponse(200, periods);
            if (url.startsWith('/api/cong-no/nhac-nop')) return jsonResponse(200, []);
            if (url.startsWith('/api/cong-no')) {
                return jsonResponse(200, { householdCount: kinds.length, totalRemaining: 0, overdueHouseholdCount: 0, overdueRemaining: 0,
                    rows: kinds.map(debtRow) });
            }
            return jsonResponse(200, []);
        }
    });
    return { ...parts, ...tools };
}

test('công nợ: ô chọn kỳ và cột Kỳ gọi kỳ theo loại', async () => {
    const ctx = await openDebts(['ThuHo', 'PhiChungCu']);

    assert.deepEqual(texts(ctx.period).slice(1).map((text) => text.split(' · ')[0]), expectedNames);
    assert.deepEqual(ctx.rows.children.map((row) => row.children[1].textContent), ['Thu hộ 12/2026', 'Phí chung cư 12/2026']);
});

test('công nợ: giấy báo nhắc nộp ghi đúng loại kỳ, lịch sử nhắc cũng vậy', async () => {
    const ctx = await openDebts(['ThuHo', 'PhiChungCu']);
    // Chọn cả hai dòng như người dùng tích ô: trình duyệt thật khớp được bộ chọn '#dbRows input[type="checkbox"]', DOM giả thì không
    for (const row of ctx.rows.children) {
        const box = row.children[0].children[0];
        box.matches = (selector) => selector === '#dbRows input[type="checkbox"]';
        box.checked = true;
        await ctx.dispatch('change', box);
    }

    await ctx.dispatch('click', ctx.openRemind);

    const sentences = ctx.notices.children.map((notice) => notice.children[2].textContent);
    assert.match(sentences[0], /theo kỳ thu hộ tháng 12\/2026 \(hạn nộp 31\/12\/2026\)/);
    assert.match(sentences[1], /theo kỳ thu tháng 12\/2026 \(hạn nộp 31\/12\/2026\)/);

    const history = ctx.rows.children[0].children[10].children[0];
    await ctx.dispatch('click', history);
    assert.equal(ctx.historyTitle.textContent, 'Lịch sử nhắc hộ HK-5 · Thu hộ 12/2026');
});

// ===== Báo cáo công nợ =====

test('báo cáo công nợ: ô chọn kỳ gọi kỳ theo loại', async () => {
    const select = fakeSelect({ name: 'kyThu', value: '' }, [['', 'Chọn kỳ thu']]);
    const form = fakeForm('drFilter', { kyThu: select });
    await loadPage('debt-report.js', {
        elements: [form, fakeSelect({ id: 'drStatus' }, [['ChuaNop', 'Chưa nộp']])],
        rootId: 'debtReport',
        respond: (url) => (url === '/api/ky-thu' ? jsonResponse(200, periods) : jsonResponse(200, {}))
    });

    assert.deepEqual(texts(select), ['Chọn kỳ thu', ...expectedNames]);
});

// ===== Cổng cư dân =====

const line = (code, name, basis, quantity, rate, amount, rateSource) =>
    ({ feeItemId: 1, code, name, calculationBasis: basis, quantity, rate, amount, rateSource });

const due = (id, kind, lines) => ({
    billingPeriodId: id, year: 2026, month: 12, kind, dueDate: '2026-12-31', createdAt: '2026-12-01T01:00:00Z',
    totalDue: lines.reduce((sum, l) => sum + l.amount, 0), totalPaid: 0, remaining: 1, status: 'ChuaNop', lines
});

async function openPortal(dues, payments = []) {
    const list = named('div', 'rpDuesList');
    const paymentRows = named('tbody', 'rpPaymentList');
    const claimForm = fakeForm('rpClaimForm', { mode: new FakeElement('select', { name: 'mode', value: 'link' }) });
    claimForm.querySelectorAll = () => [];
    await loadPage('resident-portal.js', {
        elements: [named('div', 'rpTabHousehold', { className: 'resident-portal' }), list, paymentRows, claimForm],
        rootId: 'rpTabHousehold',
        respond: (url) => {
            if (url === '/api/cu-dan/khoan-can-dong') return jsonResponse(200, dues);
            if (url === '/api/cu-dan/lich-su-thanh-toan') return jsonResponse(200, payments);
            if (url === '/api/cu-dan/ho-cua-toi') return jsonResponse(404, {});
            if (url === '/api/cu-dan/gui-xe') return jsonResponse(200, { maxSlots: 3, usedSlots: 0, vehicles: [], slots: [], vehicleTypes: [] });
            return jsonResponse(200, []);
        }
    });
    return { list, paymentRows };
}

const cardTitle = (card) => card.children[0].children[0].children[0].textContent;
const bodyRows = (card) => card.children[1].children[1].children.map((row) => texts(row));

test('cổng cư dân: mỗi kỳ có tên theo loại, kỳ phí chung cư giữ nguyên đơn giá', async () => {
    const { list } = await openPortal([
        due(2, 'ThuHo', [line('DIEN', 'Tiền điện', 'ChiSo', 120, 2375, 285000, 'BacThang')]),
        due(1, 'PhiChungCu', [line('PHI_QL', 'Phí quản lý', 'Ho', 1, 7000, 7000, 'Chung')])
    ]);

    assert.deepEqual(list.children.map(cardTitle), ['Thu hộ 12/2026', 'Phí chung cư 12/2026']);
    assert.deepEqual(bodyRows(list.children[1]), [['PHI_QL', 'Phí quản lý', 'Theo hộ', '1', '7.000 đ', '7.000 đ']]);
});

test('cổng cư dân: đơn giá bình quân bậc thang và giá riêng của căn được ghi chú, giá chung và theo loại thì không', async () => {
    const { list } = await openPortal([due(2, 'ThuHo', [
        line('DIEN', 'Điện', 'ChiSo', 120, 2375, 285000, 'BacThang'),
        line('NET', 'Internet', 'Ho', 1, 150000, 150000, 'GiaRieng'),
        line('NUOC', 'Nước', 'ChiSo', 10, 15000, 150000, 'TheoLoai'),
        line('RAC', 'Rác', 'Ho', 1, 30000, 30000, 'Chung')
    ])]);

    const rateColumn = bodyRows(list.children[0]).map((row) => row[4]);
    assert.deepEqual(rateColumn, ['2.375 đ (bình quân các bậc)', '150.000 đ (giá riêng của căn)', '15.000 đ', '30.000 đ']);
    // Cơ sở tính "Chỉ số" có nhãn tiếng Việt thay vì mã
    assert.equal(bodyRows(list.children[0])[0][2], 'Chỉ số');
});

test('cổng cư dân: lịch sử nộp ghi kỳ theo loại', async () => {
    const { paymentRows } = await openPortal([], [
        { id: 1, year: 2026, month: 12, kind: 'ThuHo', amount: 285000, paidAt: '2026-12-05', recordedAt: '2026-12-05T02:00:00Z', method: 'TienMat' },
        { id: 2, year: 2026, month: 12, kind: 'PhiChungCu', amount: 7000, paidAt: '2026-12-05', recordedAt: '2026-12-05T02:00:00Z', method: 'TienMat' }
    ]);

    assert.deepEqual(paymentRows.children.map((row) => row.children[0].textContent), ['Thu hộ 12/2026', 'Phí chung cư 12/2026']);
});
