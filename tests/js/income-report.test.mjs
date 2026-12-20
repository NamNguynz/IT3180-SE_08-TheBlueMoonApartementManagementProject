import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, jsonResponse, loadPage } from './dom-stub.mjs';

test('Thu chi: enhancedload đặt lại mốc bị xóa dù giữ nguyên section và giữ khoảng ngày đã chọn', async () => {
    const root = new FakeElement('section', { id: 'incomeReport' });
    const page = (from = '', to = '') => {
        const form = fakeForm('irFilter', {
            ky: new FakeElement('select', { value: 'Tuan' }),
            moc: new FakeElement('input'),
            from: new FakeElement('input', { value: from }),
            to: new FakeElement('input', { value: to })
        });
        root.replaceChildren(form);
        return { rootId: root.id, elements: [root, form] };
    };
    const { emitEnhancedLoad, lastUrl } = await loadPage('income-report.js', {
        ...page(),
        respond: () => jsonResponse(200, { feeTypes: [], rows: { items: [], total: 0, page: 1, pageSize: 10 } })
    });
    const params = () => new URL(lastUrl(), 'http://localhost').searchParams;
    const today = params().get('moc');
    assert.match(today, /^\d{4}-\d{2}-\d{2}$/);
    await emitEnhancedLoad(page());
    assert.equal(params().get('moc'), today);
    assert.equal(params().get('ky'), 'Tuan');

    await emitEnhancedLoad(page('2026-12-01', '2026-12-18'));
    assert.equal(params().get('from'), '2026-12-01');
    assert.equal(params().get('to'), '2026-12-18');
    assert.equal(params().has('moc'), false);
});
