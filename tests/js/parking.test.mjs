// Tự động hóa phần chạy trên trình duyệt của trang Gửi xe (wwwroot/js/parking.js, PBI-039):
// nạp danh sách, chuyển tab, và hoạt động đúng sau khi Blazor chuyển trang (enhancedload).
// Phần F5 / Back / Forward thật trên trình duyệt là bước chạy tay (cần Blazor runtime thật).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, jsonResponse, loadPage } from './dom-stub.mjs';

/** Trang Gửi xe giả với đúng các id và data-pk-tab của ParkingPage.razor. */
function buildParkingPage() {
    const root = new FakeElement('section', { id: 'parkingPage' });
    const alertBox = new FakeElement('div', { id: 'pkAlert', className: 'alert', hidden: true });
    const zonesBtn = new FakeElement('button', {
        id: 'pkTabZonesBtn', className: 'tab-button is-active', dataset: { pkTab: 'pkTabZones' }
    });
    const vehiclesBtn = new FakeElement('button', {
        id: 'pkTabVehiclesBtn', className: 'tab-button', dataset: { pkTab: 'pkTabVehicles' }
    });
    const zonesPanel = new FakeElement('div', { id: 'pkTabZones', className: 'tab-panel is-active' });
    const vehiclesPanel = new FakeElement('div', { id: 'pkTabVehicles', className: 'tab-panel' });
    const zonesEmpty = new FakeElement('div', { id: 'pkZonesEmpty', className: 'empty-state', hidden: true });
    const vehiclesEmpty = new FakeElement('div', { id: 'pkVehiclesEmpty', className: 'empty-state', hidden: true });

    zonesBtn.setAttribute('aria-selected', 'true');
    vehiclesBtn.setAttribute('aria-selected', 'false');
    zonesPanel.append(zonesEmpty);
    vehiclesPanel.append(vehiclesEmpty);
    root.append(alertBox, zonesBtn, vehiclesBtn, zonesPanel, vehiclesPanel);

    return {
        root, alertBox, zonesBtn, vehiclesBtn, zonesPanel, vehiclesPanel, zonesEmpty, vehiclesEmpty,
        elements: [root, alertBox, zonesBtn, vehiclesBtn, zonesPanel, vehiclesPanel, zonesEmpty, vehiclesEmpty]
    };
}

const emptyList = () => jsonResponse(200, []);

test('trang có khung gốc: gọi API gửi xe đúng một lần và hiện trạng thái rỗng', async () => {
    const page = buildParkingPage();
    const { requests } = await loadPage('parking.js', { elements: page.elements, respond: emptyList });

    assert.equal(requests.length, 1);
    assert.equal(requests[0].url, '/api/gui-xe');
    assert.equal(requests[0].init.credentials, 'same-origin');
    assert.equal(requests[0].init.headers.Accept, 'application/json');
    assert.equal(page.zonesEmpty.hidden, false);
    assert.equal(page.vehiclesEmpty.hidden, false);
    assert.equal(page.alertBox.hidden, true);
});

test('bấm tab Phương tiện: tab và panel đổi đúng, aria-selected theo đúng tab', async () => {
    const page = buildParkingPage();
    const { dispatch } = await loadPage('parking.js', { elements: page.elements, respond: emptyList });

    await dispatch('click', page.vehiclesBtn);

    assert.equal(page.vehiclesBtn.classList.contains('is-active'), true);
    assert.equal(page.vehiclesBtn.getAttribute('aria-selected'), 'true');
    assert.equal(page.zonesBtn.classList.contains('is-active'), false);
    assert.equal(page.zonesBtn.getAttribute('aria-selected'), 'false');
    assert.equal(page.vehiclesPanel.classList.contains('is-active'), true);
    assert.equal(page.zonesPanel.classList.contains('is-active'), false);
});

test('trang không có khung gốc (trang khác): không gọi API, bấm nút lạ không làm gì', async () => {
    const { requests, dispatch } = await loadPage('parking.js', { elements: [], respond: emptyList });
    const stray = new FakeElement('button', { dataset: { pkTab: 'pkTabVehicles' } });

    await dispatch('click', stray);

    assert.equal(requests.length, 0);
    assert.equal(stray.classList.contains('is-active'), false);
});

test('Blazor chuyển sang trang Gửi xe mới (enhancedload): gọi lại API, tab trên DOM mới bấm được, không gắn trùng sự kiện', async () => {
    const first = buildParkingPage();
    const { requests, dispatch, emitEnhancedLoad, listenerCount, blazorListenerCount } =
        await loadPage('parking.js', { elements: first.elements, respond: emptyList });
    const second = buildParkingPage();

    await emitEnhancedLoad({ elements: second.elements });

    assert.equal(requests.length, 2);
    assert.equal(second.zonesEmpty.hidden, false);
    await dispatch('click', second.vehiclesBtn);
    assert.equal(second.vehiclesBtn.classList.contains('is-active'), true);
    assert.equal(second.vehiclesPanel.classList.contains('is-active'), true);
    assert.equal(second.zonesBtn.classList.contains('is-active'), false);
    assert.equal(listenerCount('click'), 1);
    assert.equal(blazorListenerCount('enhancedload'), 1);
});

test('Blazor chuyển sang trang khác (không có khung gốc): không gọi API nữa', async () => {
    const page = buildParkingPage();
    const { requests, emitEnhancedLoad } = await loadPage('parking.js', { elements: page.elements, respond: emptyList });

    await emitEnhancedLoad({ elements: [] });

    assert.equal(requests.length, 1);
});

test('đang chờ API mà người dùng đã sang trang khác: không lỗi, không ghi vào trang mới', async () => {
    const page = buildParkingPage();
    let release;
    const { emitEnhancedLoad } = await loadPage('parking.js', {
        elements: page.elements,
        respond: () => new Promise((resolve) => { release = () => resolve(emptyList()); })
    });
    const other = new FakeElement('section', { id: 'otherPage' });

    await emitEnhancedLoad({ elements: [other] });
    release();
    await new Promise((resolve) => setTimeout(resolve, 0));

    assert.equal(other.children.length, 0);
});

test('API trả 400 FEATURE_UNAVAILABLE: hiện thông báo, không hiện trạng thái rỗng', async () => {
    const page = buildParkingPage();
    await loadPage('parking.js', {
        elements: page.elements,
        respond: () => jsonResponse(400, { code: 'FEATURE_UNAVAILABLE', message: 'Tính năng không khả dụng.' })
    });

    assert.equal(page.alertBox.hidden, false);
    assert.equal(page.alertBox.textContent, 'Tính năng không khả dụng.');
    assert.equal(page.zonesEmpty.hidden, true);
    assert.equal(page.vehiclesEmpty.hidden, true);
});

test('API trả 401: về trang đăng nhập và quay lại đúng trang này', async () => {
    const page = buildParkingPage();
    const { location } = await loadPage('parking.js', {
        elements: page.elements,
        respond: () => jsonResponse(401, null),
        pathname: '/dich-vu/gui-xe'
    });

    assert.deepEqual(location.assigned, ['/login?ReturnUrl=%2Fdich-vu%2Fgui-xe']);
    assert.equal(page.alertBox.hidden, true);
});
