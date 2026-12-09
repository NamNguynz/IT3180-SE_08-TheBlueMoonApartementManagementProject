// Đổi giao diện Modern / Vivid, lưu lựa chọn trong localStorage của trình duyệt.
// Chạy sớm trong <head> để đặt data-theme trước khi CSS vẽ, tránh nhấp nháy.
(() => {
    const KEY = 'bluemoon-theme';
    const THEMES = ['modern', 'vivid'];
    const LABELS = { modern: 'Modern', vivid: 'Vivid' };
    const root = document.documentElement;

    const normalize = (value) => (THEMES.includes(value) ? value : 'modern');
    const stored = () => {
        try { return localStorage.getItem(KEY); } catch { return null; }
    };
    // Enhanced navigation thay lại <html> từ HTML server (không có data-theme),
    // nên khi thiếu thuộc tính phải đọc lại localStorage thay vì mặc định Modern.
    const current = () => normalize(root.dataset.theme || stored());

    const sync = () => {
        const theme = current();
        // Phục hồi data-theme nếu Blazor vừa thay <html> và làm mất thuộc tính.
        if (root.dataset.theme !== theme) root.dataset.theme = theme;
        const label = LABELS[theme];
        document.querySelectorAll('.theme-toggle-text').forEach((node) => {
            // Chỉ ghi khi khác để MutationObserver không lặp vô hạn (childList đổi mỗi lần gán textContent).
            if (node.textContent !== label) node.textContent = label;
        });
        document.querySelectorAll('#themeToggle').forEach((node) => {
            if (node.dataset.theme !== theme) node.dataset.theme = theme;
            const title = `Giao diện ${label} - bấm để đổi`;
            if (node.title !== title) node.title = title;
        });
    };

    const apply = (theme) => {
        const next = normalize(theme);
        root.dataset.theme = next;
        try { localStorage.setItem(KEY, next); } catch { /* trình duyệt chặn localStorage */ }
        sync();
        // Cho các trang có biểu đồ vẽ lại theo màu token mới.
        window.dispatchEvent(new CustomEvent('bluemoon:themechange', { detail: { theme: next } }));
    };

    // Đặt ngay khi script chạy (script nằm trong head, trước CSS)
    root.dataset.theme = normalize(stored());

    document.addEventListener('click', (event) => {
        if (!event.target.closest?.('#themeToggle')) return;
        apply(current() === 'modern' ? 'vivid' : 'modern');
    });

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', sync, { once: true });
    } else {
        sync();
    }

    // Blazor enhanced navigation thay topbar: đồng bộ lại nhãn sau mỗi lần DOM đổi.
    new MutationObserver(sync).observe(document.documentElement, { childList: true, subtree: true });
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', sync);
})();
