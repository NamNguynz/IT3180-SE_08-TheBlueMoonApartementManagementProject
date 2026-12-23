// Tab Tổng quan của cổng cư dân (wwwroot/js/resident-portal.js): lời chào, căn hộ của tôi,
// công nợ + kỳ phí hiện tại, phản ánh và lịch sử thanh toán gần đây.
// Bố cục và màu sắc là bước chạy tay.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, fakeForm, jsonResponse, loadPage } from './dom-stub.mjs';

const named = (tag, id, props = {}) => new FakeElement(tag, { id, ...props });
const rowsOf = (tbody) => tbody.children.map((row) => row.children.map((cell) => cell.textContent));
const textsOf = (container) => container.children.map((child) => child.textContent);

const home = {
    fullName: 'Nguyễn Văn Chủ',
    apartments: [
        { apartmentId: 1, code: 'A-101', buildingName: 'Tòa A', floor: 1, area: 68.5, status: 'DangChoThue', isResiding: true, ownershipRole: 'NguoiThue' },
        { apartmentId: 3, code: 'B-201', buildingName: 'Tòa B', floor: 2, area: 80, status: 'DaChoThue', isResiding: false, ownershipRole: 'ChuSoHuu' }
    ]
};

const dues = [
    {
        billingPeriodId: 1, year: 2026, month: 12, kind: 'PhiChungCu', dueDate: '2026-12-31', createdAt: '2026-12-01T00:00:00Z',
        totalDue: 500000, totalPaid: 200000, remaining: 300000, status: 'NopMotPhan', lines: []
    },
    {
        billingPeriodId: 2, year: 2026, month: 11, kind: 'PhiChungCu', dueDate: '2026-11-30', createdAt: '2026-11-01T00:00:00Z',
        totalDue: 100000, totalPaid: 110000, remaining: -10000, status: 'DaNopDu', lines: []
    }
];

const payments = [
    { id: 1, year: 2026, month: 12, kind: 'PhiChungCu', amount: 200000, paidAt: '2026-12-01T00:00:00Z', recordedAt: '2026-12-02T00:00:00Z', method: 'ChuyenKhoan', reference: 'FT1', note: null }
];

const complaints = [
    { id: 1, code: 'PA-0001', householdNumber: 'HK-0001', createdBy: 'cudan', type: 'Phản ánh', content: 'Thang máy kêu to', attachments: [], status: 'Resolved', reply: 'Đã sửa', createdAt: '2026-12-10T03:00:00Z', updatedAt: '2026-12-11T03:00:00Z' }
];

function buildPage() {
    const roleOption = (value, text) => new FakeElement('option', { value, textContent: text });
    const parts = {
        root: named('div', 'rpTabHousehold', { className: 'resident-portal' }),
        claimForm: fakeForm('rpClaimForm', { mode: new FakeElement('select', { name: 'mode', value: 'link' }) }),
        homeGreeting: named('h2', 'rpHomeGreeting'),
        homeSubtitle: named('p', 'rpHomeSubtitle'),
        apartmentList: named('div', 'rpHomeApartmentList'),
        apartmentEmpty: named('p', 'rpHomeApartmentEmpty', { hidden: true }),
        apartmentCount: named('span', 'rpHomeApartmentCount'),
        debtSummary: named('div', 'rpHomeDebtSummary'),
        debtBadge: named('span', 'rpHomeDebtBadge'),
        currentPeriod: named('div', 'rpHomeCurrentPeriod'),
        complaints: named('div', 'rpHomeComplaints'),
        complaintsEmpty: named('p', 'rpHomeComplaintsEmpty', { hidden: true }),
        paymentRows: named('tbody', 'rpHomePaymentRows'),
        paymentEmpty: named('p', 'rpHomePaymentEmpty', { hidden: true }),
        ownershipLabels: named('datalist', 'rpOwnershipRoleLabels', {
            options: [roleOption('ChuSoHuu', 'Chủ sở hữu'), roleOption('NguoiThue', 'Người thuê')]
        }),
        paymentMethodLabels: named('datalist', 'rpPaymentMethodLabels', {
            options: [roleOption('ChuyenKhoan', 'Chuyển khoản'), roleOption('TienMat', 'Tiền mặt')]
        })
    };
    parts.elements = Object.values(parts);
    return parts;
}

async function open({ homeResponse = () => jsonResponse(200, home), duesResponse = () => jsonResponse(200, dues) } = {}) {
    const page = buildPage();
    const tools = await loadPage('resident-portal.js', {
        elements: page.elements,
        rootId: 'rpTabHousehold',
        absent: ['rpTabServices'],
        respond: (url) => {
            if (url === '/api/cu-dan/trang-chu') return homeResponse();
            if (url === '/api/cu-dan/khoan-can-dong') return duesResponse();
            if (url === '/api/cu-dan/lich-su-thanh-toan') return jsonResponse(200, payments);
            if (url === '/api/cong-dong/phan-anh') return jsonResponse(200, complaints);
            if (url === '/api/cu-dan/chung-tu') return jsonResponse(200, { noticePeriodIds: [], receipts: [] });
            if (url === '/api/cu-dan/ho-cua-toi') return jsonResponse(404, {});
            if (url === '/api/cu-dan/gui-xe') return jsonResponse(200, { maxSlots: 3, usedSlots: 0, vehicles: [], slots: [], vehicleTypes: [] });
            return jsonResponse(200, []);
        }
    });
    return { page, ...tools };
}

test('Tổng quan: lời chào, căn hộ đang ở/sở hữu kèm badge và thông tin căn', async () => {
    const { page } = await open();

    assert.equal(page.homeGreeting.textContent, 'Xin chào, Nguyễn Văn Chủ');
    assert.equal(page.homeSubtitle.textContent, 'Bạn đang ở căn hộ A-101 · Tòa A.');
    assert.equal(page.apartmentCount.textContent, '2 căn hộ');
    assert.equal(page.apartmentEmpty.hidden, true);

    const [living, owned] = page.apartmentList.children;
    assert.deepEqual(textsOf(living.children[0]), ['A-101', 'Đang ở', 'Người thuê']);
    assert.equal(living.children[1].textContent, 'Tòa A · Tầng 1 · 68,5 m²');
    assert.deepEqual(textsOf(owned.children[0]), ['B-201', 'Chủ sở hữu']);
    assert.equal(owned.children[1].textContent, 'Tòa B · Tầng 2 · 80 m²');
});

test('Tổng quan: công nợ cộng các kỳ còn thiếu và hiện kỳ phí mới nhất', async () => {
    const { page } = await open();

    assert.equal(page.debtBadge.textContent, 'Còn khoản chưa đóng');
    assert.equal(page.debtBadge.className, 'badge badge-warn');
    assert.deepEqual(page.debtSummary.children.map((item) => item.children.map((child) => child.textContent)),
        [
            ['Tổng còn thiếu', '290.000 đ'],
            ['Kỳ chưa đóng đủ', '1 kỳ'],
            ['Số kỳ phát sinh', '2 kỳ']
        ]);
    const box = page.currentPeriod.children[0];
    assert.equal(box.children[0].textContent, 'Kỳ phí hiện tại: Phí chung cư 12/2026');
    assert.equal(box.children[1].textContent,
        'Hạn nộp 31/12/2026 · Phải nộp 500.000 đ · Đã nộp 200.000 đ · Còn thiếu 300.000 đ');
});

test('Tổng quan: không còn nợ thì badge báo đã đóng đủ', async () => {
    const { page } = await open({
        duesResponse: () => jsonResponse(200, [{ ...dues[0], remaining: 0, status: 'DaNopDu' }])
    });

    assert.equal(page.debtBadge.textContent, 'Đã đóng đủ');
    assert.equal(page.debtBadge.className, 'badge badge-ok');
});

test('Tổng quan: lịch sử thanh toán gần đây chỉ lấy 5 lần mới nhất', async () => {
    const { page } = await open();

    assert.deepEqual(rowsOf(page.paymentRows), [
        ['Phí chung cư 12/2026', '200.000 đ', '01/12/2026', 'Chuyển khoản']
    ]);
    assert.equal(page.paymentEmpty.hidden, true);
});

test('Tổng quan: phản ánh của tôi có mã, loại, trạng thái và phản hồi', async () => {
    const { page } = await open();

    const [item] = page.complaints.children;
    assert.deepEqual(textsOf(item.children[0]), ['PA-0001', 'Phản ánh', 'Đã giải quyết']);
    assert.equal(item.children[1].textContent, 'Thang máy kêu to');
    assert.ok(item.children[2].textContent.startsWith('Gửi '));
    assert.ok(item.children[2].textContent.includes('10/12/2026'));
    assert.ok(item.children[2].textContent.includes('Phản hồi: Đã sửa'));
    assert.equal(page.complaintsEmpty.hidden, true);
});

test('Tổng quan: tài khoản chưa liên kết nhân khẩu (404) vẫn có lời chào và gợi ý gửi yêu cầu', async () => {
    const { page } = await open({ homeResponse: () => jsonResponse(404, {}) });

    assert.equal(page.homeGreeting.textContent, 'Xin chào');
    assert.ok(page.homeSubtitle.textContent.includes('gửi yêu cầu liên kết'));
    assert.equal(page.apartmentList.children.length, 0);
    assert.equal(page.apartmentEmpty.hidden, false);
});
