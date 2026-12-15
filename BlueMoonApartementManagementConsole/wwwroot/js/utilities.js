// Trang Điện nước (/dich-vu/dien-nuoc): chuyển tab và nạp danh sách từ API.
(() => {
    const el = (id) => document.getElementById(id);
    const root = () => el('utilityPage');

    const api = async (url) => {
        const res = await fetch(url, {
            method: 'GET',
            credentials: 'same-origin',
            headers: { Accept: 'application/json' }
        });
        if (res.status === 401) {
            window.redirectToLogin();
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await res.json(); } catch { /* không phải JSON */ }
        return { ok: res.ok, status: res.status, data };
    };

    const showAlert = (message) => {
        const box = el('utAlert');
        box.className = 'alert';
        box.textContent = message;
        box.hidden = false;
    };

    const switchTab = (tabId) => {
        const page = root();
        if (!page) return;
        page.querySelectorAll('[data-ut-tab]').forEach((button) => {
            const active = button.dataset.utTab === tabId;
            button.classList.toggle('is-active', active);
            button.setAttribute('aria-selected', String(active));
        });
        page.querySelectorAll('.tab-panel').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === tabId);
        });
    };

    const load = async () => {
        if (!root()) return;
        el('utAlert').hidden = true;

        const result = await api('/api/dien-nuoc');
        // Người dùng có thể đã chuyển sang trang khác trong lúc chờ API
        if (!root() || result.status === 401) return;
        if (!result.ok) {
            showAlert(result.data?.message ?? 'Không tải được dữ liệu điện nước.');
            return;
        }

        const empty = Array.isArray(result.data) && result.data.length === 0;
        el('utProvidersEmpty').hidden = !empty;
        el('utRatesEmpty').hidden = !empty;
        el('utReadingsEmpty').hidden = !empty;
    };

    document.addEventListener('click', (event) => {
        const tab = event.target.closest?.('[data-ut-tab]');
        if (tab) switchTab(tab.dataset.utTab);
    });

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
