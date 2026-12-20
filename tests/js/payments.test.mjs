import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeSelect, flush, jsonResponse, loadPage } from './dom-stub.mjs';

test('đổi kỳ khi đang tải: phản hồi cũ không thay bảng hay kỳ được mở để thu tiền', async () => {
    const period = fakeSelect({ id: 'pmPeriod', value: '2' });
    const due = new FakeElement('strong', { id: 'pmDue' });
    const rows = new FakeElement('tbody', { id: 'pmHouseholds' });
    const household = { householdId: 5, householdNumber: 'HK-5', status: 'ChuaNop' };
    const periods = [
        { id: 2, year: 2026, month: 12, kind: 'ThuHo' },
        { id: 1, year: 2026, month: 12, kind: 'PhiChungCu' }
    ];
    const collection = (billingPeriodId, amountDue) => jsonResponse(200, {
        billingPeriodId, amountDue, amountPaid: 0, remaining: amountDue,
        households: [{ ...household, amountDue, amountPaid: 0, remaining: amountDue }]
    });
    let release;
    const first = new Promise((resolve) => { release = resolve; });
    const { dispatch, lastUrl, requests } = await loadPage('payments.js', {
        rootId: 'payments',
        elements: [period, due, rows, fakeSelect({ id: 'pmStatusLabels' })],
        respond: (url) => {
            if (url === '/api/ky-thu') return jsonResponse(200, periods);
            if (url === '/api/thu-tien/ky-thu/2') return first;
            if (url === '/api/thu-tien/ky-thu/1') return collection(1, 1340000);
            return jsonResponse(404, {});
        }
    });
    assert.equal(lastUrl(), '/api/thu-tien/ky-thu/2');
    period.value = '1';
    await dispatch('change', period);
    assert.equal(due.textContent, '1.340.000 đ');

    release(collection(2, 1432000));
    await flush();
    assert.equal(due.textContent, '1.340.000 đ');
    const open = rows.querySelector('[data-action="open"]');
    const count = requests.length;
    period.value = '2';
    await dispatch('click', open);
    assert.equal(requests.length, count, 'không mở hộ của bảng khác kỳ đang chọn');
    period.value = '1';
    await dispatch('click', open);
    assert.equal(lastUrl(), '/api/thu-tien/ky-thu/1/ho/5');
});
