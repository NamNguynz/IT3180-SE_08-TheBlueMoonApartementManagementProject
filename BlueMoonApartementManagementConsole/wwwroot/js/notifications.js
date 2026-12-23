// Chuông thông báo ở topbar: hiện 5 thông báo mới nhất; nút "Xem tất cả" do Razor render.
(() => {
    const POPOVER = '[data-notif-popover]';
    const TOGGLE = '[data-action="toggle-notifications"]';
    const popover = () => document.querySelector(POPOVER);
    const list = () => document.querySelector(`${POPOVER} [data-notif-list]`);

    const message = (text) => {
        const p = document.createElement('p');
        p.className = 'notif-empty muted small';
        p.textContent = text;
        return p;
    };

    const formatTime = (value) => {
        if (!value) return '';
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) return '';
        return new Intl.DateTimeFormat('vi-VN', {
            timeZone: 'Asia/Ho_Chi_Minh',
            day: '2-digit', month: '2-digit', year: 'numeric',
            hour: '2-digit', minute: '2-digit'
        }).format(date);
    };

    const render = (items) => {
        const box = list();
        if (!box) return;

        box.replaceChildren();
        if (items.length === 0) {
            box.append(message('Chưa có thông báo nào.'));
            return;
        }

        items.forEach((item) => {
            const row = document.createElement('div');
            row.className = 'notif-item' + (item.isRead ? '' : ' is-unread');

            const body = document.createElement('div');
            const title = document.createElement('span');
            title.className = 'notif-title';
            title.textContent = item.title;
            const meta = document.createElement('span');
            meta.className = 'notif-meta';
            meta.textContent = formatTime(item.publishedAt);
            body.append(title, meta);

            row.append(body);
            box.append(row);
        });
    };

    // Badge số chưa đọc cạnh mục thông báo ở sidebar (API đếm riêng, không tải cả danh sách).
    const refreshBadge = async () => {
        const badges = [...document.querySelectorAll('[data-notif-badge]')];
        if (!badges.length) return;
        try {
            const res = await fetch('/api/cong-dong/thong-bao/chua-doc', {
                credentials: 'same-origin',
                headers: { Accept: 'application/json' }
            });
            if (res.status === 401 || !res.ok) return;
            const data = await res.json();
            const count = Number(data?.count ?? 0);
            badges.forEach((badge) => {
                badge.textContent = count > 99 ? '99+' : String(count);
                badge.hidden = count === 0;
            });
            const dot = document.querySelector('[data-notif-dot]');
            if (dot) dot.hidden = count === 0;
        } catch {
            // Lỗi mạng: giữ badge cũ, lần tải sau cập nhật lại.
        }
    };
    window.refreshNotificationBadge = refreshBadge;
    void refreshBadge();

    const load = async () => {
        const box = list();
        if (!box) return;
        box.replaceChildren(message('Đang tải…'));
        void refreshBadge();

        try {
            const res = await fetch('/api/cong-dong/thong-bao', {
                credentials: 'same-origin',
                headers: { Accept: 'application/json' }
            });
            if (res.status === 401) {
                window.redirectToLogin?.();
                return;
            }
            if (!res.ok) {
                box.replaceChildren(message('Không tải được thông báo.'));
                return;
            }

            const data = await res.json();
            const items = (Array.isArray(data) ? data : []).slice(0, 5);
            const dot = document.querySelector('[data-notif-dot]');
            if (dot) dot.hidden = !items.some((item) => !item.isRead);
            render(items);
        } catch {
            box.replaceChildren(message('Lỗi kết nối.'));
        }
    };

    document.addEventListener('click', (event) => {
        const button = event.target.closest?.(TOGGLE);
        if (button) {
            const pop = popover();
            if (!pop) return;
            const willOpen = pop.hidden;
            pop.hidden = !willOpen;
            button.setAttribute('aria-expanded', String(willOpen));
            if (willOpen) void load();
            return;
        }

        if (!event.target.closest?.('.notif-wrap')) {
            const pop = popover();
            if (pop && !pop.hidden) {
                pop.hidden = true;
                document.querySelector(TOGGLE)?.setAttribute('aria-expanded', 'false');
            }
        }
    });
})();
