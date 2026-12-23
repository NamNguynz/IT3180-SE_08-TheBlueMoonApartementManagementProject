// DOM giả tối thiểu để chạy file JS thật của trang (wwwroot/js) trong Node, không cần trình duyệt hay gói ngoài.
// Chạy: node --test tests/js/*.test.mjs
//
// Giới hạn: đây không phải trình duyệt. Test kiểm logic của file JS (gửi API gì, ghi chữ gì vào ô nào,
// nút nào bị tắt, chuyển trang đi đâu), không kiểm màu sắc, bố cục, CSS.
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const JS_DIR = path.resolve(path.dirname(fileURLToPath(import.meta.url)),
    '../../BlueMoonApartementManagementConsole/wwwroot/js');

/** style giả: chỉ có setProperty/getPropertyValue, đủ cho biến CSS như --cell-size. */
export function fakeStyle() {
    const values = {};
    return {
        setProperty: (name, value) => { values[name] = String(value); },
        getPropertyValue: (name) => values[name] ?? ''
    };
}

/** Phần tử giả. Ghi bằng innerHTML/outerHTML/insertAdjacentHTML sẽ ném lỗi: trang phải ghi chữ bằng textContent. */
export class FakeElement {
    constructor(tag = 'div', props = {}) {
        this.tagName = tag.toUpperCase();
        this.id = '';
        this.className = '';
        this.textContent = '';
        this.value = '';
        this.hidden = false;
        this.disabled = false;
        this.dataset = {};
        this.children = [];
        this.parentElement = null;
        this.attributes = {};
        this.style = fakeStyle();
        Object.assign(this, props);
    }

    appendChild(child) {
        // Khi gắn vào cha mới, trình duyệt chuyển phần tử ra khỏi cha cũ.
        if (child.parentElement) {
            const siblings = child.parentElement.children;
            const index = siblings.indexOf(child);
            if (index !== -1) siblings.splice(index, 1);
        }
        child.parentElement = this;
        this.children.push(child);
        return child;
    }

    append(...children) {
        children.forEach((c) => this.appendChild(c));
    }

    replaceChildren(...children) {
        for (const child of this.children) child.parentElement = null;
        this.children = [];
        this.append(...children);
    }

    /** classList đọc, ghi trên className, giống trình duyệt. */
    get classList() {
        const names = () => this.className.split(/\s+/).filter(Boolean);
        const save = (list) => { this.className = list.join(' '); };
        return {
            contains: (name) => names().includes(name),
            add: (...added) => save([...new Set([...names(), ...added])]),
            remove: (...removed) => save(names().filter((n) => !removed.includes(n))),
            toggle: (name, force) => {
                const has = names().includes(name);
                const want = force === undefined ? !has : Boolean(force);
                if (want && !has) save([...names(), name]);
                if (!want && has) save(names().filter((n) => n !== name));
                return want;
            }
        };
    }

    setAttribute(name, value) {
        if (name === 'id') this.id = String(value);
        else this.attributes[name] = String(value);
    }

    getAttribute(name) {
        return name === 'id' ? this.id : (this.attributes[name] ?? null);
    }

    /**
     * Bộ chọn đơn giản: '#id', '.class', '[data-ten-thuoc-tinh]' (có thuộc tính data-*), '[data-ten-thuoc-tinh="giá trị"]' hoặc tên thẻ;
     * nhiều bộ chọn cách nhau bằng dấu phẩy. Thuộc tính data-* đọc từ dataset kiểu camelCase như trình duyệt (data-pk-tab ↔ pkTab).
     */
    matches(selector) {
        return selector.split(',').map((s) => s.trim()).some((s) => {
            if (s.startsWith('#')) return this.id === s.slice(1);
            if (s.startsWith('.')) return this.classList.contains(s.slice(1));
            const data = /^\[data-([a-z0-9-]+)(?:="([^"]*)")?\]$/.exec(s);
            if (data) {
                const key = data[1].replace(/-([a-z0-9])/g, (_, c) => c.toUpperCase());
                return data[2] === undefined ? this.dataset[key] !== undefined : String(this.dataset[key]) === data[2];
            }
            return this.tagName === s.toUpperCase();
        });
    }

    closest(selector) {
        for (let node = this; node; node = node.parentElement) {
            if (node.matches?.(selector)) return node;
        }
        return null;
    }

    *descendants() {
        for (const child of this.children) {
            yield child;
            if (child.descendants) yield* child.descendants();
        }
    }

    querySelectorAll(selector) {
        return [...this.descendants()].filter((e) => e.matches?.(selector));
    }

    querySelector(selector) {
        return this.querySelectorAll(selector)[0] ?? null;
    }

    contains(node) {
        for (let n = node; n; n = n.parentElement) {
            if (n === this) return true;
        }
        return false;
    }

    focus() { }
    scrollIntoView() { }

    set innerHTML(html) { throw new Error(`Không được ghi innerHTML: ${html}`); }
    get innerHTML() { throw new Error('Không được đọc innerHTML'); }
    set outerHTML(html) { throw new Error(`Không được ghi outerHTML: ${html}`); }
    insertAdjacentHTML(_, html) { throw new Error(`Không được dùng insertAdjacentHTML: ${html}`); }
}

/** Form giả: elements.namedItem(tên) trả ô nhập, reset() đưa mọi ô về giá trị ban đầu. */
export function fakeForm(id, fields, { submitButton } = {}) {
    const defaults = Object.fromEntries(Object.entries(fields).map(([name, f]) => [name, f.value]));
    const form = new FakeElement('form', { id });
    form.resetCount = 0;
    form.elements = { namedItem: (name) => fields[name] ?? null };
    form.reset = () => {
        form.resetCount++;
        for (const [name, f] of Object.entries(fields)) f.value = defaults[name];
    };
    form.querySelector = (selector) => (selector === 'button[type="submit"]' ? submitButton ?? null : null);
    Object.values(fields).forEach((f) => { f.parentElement = form; });
    if (submitButton) submitButton.parentElement = form;
    return form;
}

/** Ô select giả: options luôn là các phần tử con, giống trình duyệt (kể cả khi trang replaceChildren). */
export function fakeSelect(props, options = []) {
    const select = new FakeElement('select', props);
    Object.defineProperty(select, 'options', { get: () => select.children });
    select.replaceChildren(...options.map(([value, text]) => new FakeElement('option', { value, textContent: text })));
    return select;
}

/** Phản hồi fetch giả. */
export const jsonResponse = (status, body) => ({
    status,
    ok: status >= 200 && status < 300,
    json: async () => body
});

/** Chờ các promise đang dở (fetch, res.json, render) chạy xong. */
export const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

/**
 * Nạp một file trong wwwroot/js vào trang giả.
 * elements: các phần tử có id trên trang. respond(url, init): trả phản hồi cho mỗi lần fetch.
 * elementFromPoint (tùy chọn): (x, y) => phần tử tại tọa độ đó, cho trang tìm ô khi kéo chuột.
 * confirm (tùy chọn): (thông điệp) => true/false, trả lời hộp thoại window.confirm. Mặc định đồng ý.
 * rootId (tùy chọn): id của phần tử bao cả trang. Khi có rootId, phần tử chưa có cha được gắn vào root,
 * và id nào trang hỏi mà test không khai báo thì tạo tự động (test không kiểm các phần tử này).
 * absent (tùy chọn): các id mà nếu test không khai báo thì getElementById trả null như trình duyệt, để test được trang
 * thiếu một phần (vd: tab chỉ có khi bật cờ).
 */
export async function loadPage(scriptName, {
    elements, respond, rootId, absent = [], pathname = '/', elementFromPoint = () => null, confirm = () => true
}) {
    let byId = new Map();
    let root = null;
    const listeners = {};
    const blazorListeners = {};
    const requests = [];
    const created = [];

    /** Đặt các phần tử của một trang vào DOM giả (lúc nạp trang, và mỗi lần Blazor thay DOM khi chuyển trang). */
    const installPage = (pageElements, pageRootId) => {
        byId = new Map(pageElements.map((e) => [e.id, e]));
        root = null;
        if (pageRootId) {
            root = byId.get(pageRootId) ?? new FakeElement('section', { id: pageRootId });
            byId.set(pageRootId, root);
            for (const e of pageElements) {
                if (e !== root && !e.parentElement) root.appendChild(e);
            }
        }
    };
    installPage(elements, rootId);

    const findById = (id) => {
        if (byId.has(id)) return byId.get(id);
        const found = root?.querySelector(`#${id}`);
        if (found) return found;
        if (!root || absent.includes(id)) return null;
        const auto = new FakeElement('div', { id });
        root.appendChild(auto);
        byId.set(id, auto);
        return auto;
    };

    const document = {
        documentElement: new FakeElement('html'),
        getElementById: (id) => (root ? findById(id) : byId.get(id) ?? null),
        // Chỉ hỗ trợ dạng '#root #id' hoặc '#id' như các file trong wwwroot/js đang dùng
        querySelector: (selector) => {
            const last = selector.trim().split(/\s+/).at(-1);
            if (last.startsWith('#')) return findById(last.slice(1));
            if (root?.matches?.(last)) return root;
            return root?.querySelector(last) ?? null;
        },
        // Như querySelector: chỉ hiểu bộ chọn đơn giản, với bộ chọn có nhiều phần thì dùng phần cuối ('.a .b' -> '.b')
        querySelectorAll: (selector) => {
            const last = selector.trim().split(/\s+/).at(-1);
            return last.startsWith('#') ? [findById(last.slice(1))].filter(Boolean) : root?.querySelectorAll(last) ?? [];
        },
        elementFromPoint: (x, y) => elementFromPoint(x, y),
        createElement: (tag) => {
            const e = new FakeElement(tag);
            created.push(e);
            return e;
        },
        addEventListener: (type, fn) => { (listeners[type] ??= []).push(fn); }
    };
    // new Option(chữ, giá trị) như trình duyệt
    function Option(text, value) {
        return new FakeElement('option', { textContent: text, value });
    }
    class MutationObserver {
        observe() { }
        disconnect() { }
    }
    const location = {
        pathname,
        search: '',
        assigned: [],
        assign(url) { this.assigned.push(url); }
    };
    const fetch = async (url, init) => {
        requests.push({ url: String(url), init });
        return respond(String(url), init);
    };

    // Giống wwwroot/js/session.js: về /login nhưng giữ trang đang dở.
    const redirectToLogin = () => {
        location.assign('/login?ReturnUrl=' + encodeURIComponent(location.pathname + location.search));
    };

    // Giống blazor.web.js: window.Blazor.addEventListener('enhancedload', fn); chỉ nhận enhancedload.
    const Blazor = {
        addEventListener: (type, fn) => { (blazorListeners[type] ??= []).push(fn); }
    };

    const confirms = [];
    const window = {
        redirectToLogin,
        Blazor,
        addEventListener: () => { },
        removeEventListener: () => { },
        confirm: (message) => {
            confirms.push(message);
            return confirm(message);
        }
    };

    const context = vm.createContext({
        document, window, location, fetch, URLSearchParams, FormData, setTimeout, clearTimeout, console, Option, MutationObserver
    });
    const source = readFileSync(path.join(JS_DIR, scriptName), 'utf8');
    vm.runInContext(source, context, { filename: scriptName });
    await flush();

    /**
     * Phát một sự kiện như trình duyệt (click, submit, change, pointerdown...) rồi chờ trang xử lý xong.
     * extra: thuộc tính thêm của sự kiện, vd { clientX, clientY, button: 0 } cho sự kiện chuột.
     */
    const dispatch = async (type, target, extra = {}) => {
        const event = { type, target, defaultPrevented: false, preventDefault() { this.defaultPrevented = true; }, ...extra };
        for (const fn of listeners[type] ?? []) await fn(event);
        await flush();
        return event;
    };

    /**
     * Giả lập chuyển trang bằng enhanced navigation của Blazor: DOM cũ bị thay bằng DOM của trang mới
     * (phần tử mới hoàn toàn), script KHÔNG được nạp lại, rồi Blazor phát sự kiện enhancedload.
     * Trang đích không có phần tử của trang mình thì truyền elements khác (hoặc rỗng).
     */
    const emitEnhancedLoad = async ({ elements: nextElements, rootId: nextRootId } = { elements: [] }) => {
        installPage(nextElements, nextRootId);
        for (const fn of blazorListeners.enhancedload ?? []) await fn();
        await flush();
    };

    return {
        requests, created, confirms, location, dispatch, emitEnhancedLoad,
        lastUrl: () => requests.at(-1)?.url,
        /** Số hàm đã gắn vào document cho một loại sự kiện (kiểm không gắn trùng sau mỗi lần chuyển trang). */
        listenerCount: (type) => (listeners[type] ?? []).length,
        /** Số hàm đã đăng ký với window.Blazor cho một loại sự kiện (enhancedload). */
        blazorListenerCount: (type) => (blazorListeners[type] ?? []).length
    };
}
