// Tự động hóa phần chạy trên trình duyệt của trang Điện nước (wwwroot/js/utilities.js, PBI-040):
// nạp danh sách, chuyển tab, và hoạt động đúng sau khi Blazor chuyển trang (enhancedload).
// Phần F5 / Back / Forward thật trên trình duyệt là bước chạy tay (cần Blazor runtime thật).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FakeElement, jsonResponse, loadPage } from './dom-stub.mjs';

const TABS = [
    ['Providers', 'utTabProviders'],
    ['Rates', 'utTabRates'],
    ['Readings', 'utTabReadings']
];

/** Trang Điện nước giả với đúng các id và data-ut-tab của UtilitiesPage.razor. */
function buildUtilitiesPage() {
    const root = new FakeElement('section', { id: 'utilityPage' });
    const alertBox = new FakeElement('div', { id: 'utAlert', className: 'alert', hidden: true });
    root.append(alertBox);
    const elements = [root, alertBox];
    const buttons = {};
    const panels = {};
    const empties = {};

    TABS.forEach(([name, panelId], index) => {
        const button = new FakeElement('button', {
            id: `${panelId}Btn`, className: index === 0 ? 'tab-button is-active' : 'tab-button', dataset: { utTab: panelId }
        });
        button.setAttribute('aria-selected', String(index === 0));
        const panel = new FakeElement('div', { id: panelId, className: index === 0 ? 'tab-panel is-active' : 'tab-panel' });
        const empty = new FakeElement('div', { id: `ut${name}Empty`, className: 'empty-state', hidden: true });
        panel.append(empty);
        root.append(button, panel);
        elements.push(button, panel, empty);
        buttons[name] = button;
        panels[name] = panel;
        empties[name] = empty;
    });

    return { root, alertBox, buttons, panels, empties, elements };
}

const emptyList = () => jsonResponse(200, []);

test('trang có khung gốc: gọi API điện nước đúng một lần và hiện trạng thái rỗng ở cả 3 tab', async () => {
    const page = buildUtilitiesPage();
    const { requests } = await loadPage('utilities.js', { elements: page.elements, respond: emptyList });

    assert.equal(requests.length, 1);
    assert.equal(requests[0].url, '/api/dien-nuoc');
    assert.equal(requests[0].init.credentials, 'same-origin');
    assert.equal(requests[0].init.headers.Accept, 'application/json');
    for (const [name] of TABS) assert.equal(page.empties[name].hidden, false, name);
    assert.equal(page.alertBox.hidden, true);
});

test('bấm lần lượt từng tab: chỉ tab và panel được bấm là active, aria-selected theo đúng tab', async () => {
    const page = buildUtilitiesPage();
    const { dispatch } = await loadPage('utilities.js', { elements: page.elements, respond: emptyList });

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

test('trang không có khung gốc (trang khác): không gọi API, bấm nút lạ không làm gì', async () => {
    const { requests, dispatch } = await loadPage('utilities.js', { elements: [], respond: emptyList });
    const stray = new FakeElement('button', { dataset: { utTab: 'utTabRates' } });

    await dispatch('click', stray);

    assert.equal(requests.length, 0);
    assert.equal(stray.classList.contains('is-active'), false);
});

test('Blazor chuyển sang trang Điện nước mới (enhancedload): gọi lại API, tab trên DOM mới bấm được, không gắn trùng sự kiện', async () => {
    const first = buildUtilitiesPage();
    const { requests, dispatch, emitEnhancedLoad, listenerCount, blazorListenerCount } =
        await loadPage('utilities.js', { elements: first.elements, respond: emptyList });
    const second = buildUtilitiesPage();

    await emitEnhancedLoad({ elements: second.elements });

    assert.equal(requests.length, 2);
    assert.equal(second.empties.Rates.hidden, false);
    await dispatch('click', second.buttons.Readings);
    assert.equal(second.buttons.Readings.classList.contains('is-active'), true);
    assert.equal(second.panels.Readings.classList.contains('is-active'), true);
    assert.equal(second.buttons.Providers.classList.contains('is-active'), false);
    assert.equal(listenerCount('click'), 1);
    assert.equal(blazorListenerCount('enhancedload'), 1);
});

test('Blazor chuyển sang trang khác (không có khung gốc): không gọi API nữa', async () => {
    const page = buildUtilitiesPage();
    const { requests, emitEnhancedLoad } = await loadPage('utilities.js', { elements: page.elements, respond: emptyList });

    await emitEnhancedLoad({ elements: [] });

    assert.equal(requests.length, 1);
});

test('đang chờ API mà người dùng đã sang trang khác: không lỗi, không ghi vào trang mới', async () => {
    const page = buildUtilitiesPage();
    let release;
    const { emitEnhancedLoad } = await loadPage('utilities.js', {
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
    const page = buildUtilitiesPage();
    await loadPage('utilities.js', {
        elements: page.elements,
        respond: () => jsonResponse(400, { code: 'FEATURE_UNAVAILABLE', message: 'Tính năng không khả dụng.' })
    });

    assert.equal(page.alertBox.hidden, false);
    assert.equal(page.alertBox.textContent, 'Tính năng không khả dụng.');
    for (const [name] of TABS) assert.equal(page.empties[name].hidden, true, name);
});

test('API trả 401: về trang đăng nhập và quay lại đúng trang này', async () => {
    const page = buildUtilitiesPage();
    const { location } = await loadPage('utilities.js', {
        elements: page.elements,
        respond: () => jsonResponse(401, null),
        pathname: '/dich-vu/dien-nuoc'
    });

    assert.deepEqual(location.assigned, ['/login?ReturnUrl=%2Fdich-vu%2Fdien-nuoc']);
    assert.equal(page.alertBox.hidden, true);
});
