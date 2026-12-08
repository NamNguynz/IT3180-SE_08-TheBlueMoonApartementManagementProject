// Khối tài khoản ở đáy sidebar: mở danh sách vai trò và đổi vai trò đang dùng của phiên hiện tại.
(() => {
    let bound = false;

    const closeAll = () => {
        document.querySelectorAll('[data-account-menu]').forEach((wrap) => {
            const menu = wrap.querySelector('[data-role-menu]');
            const toggle = wrap.querySelector('[data-action="toggle-roles"]');
            if (menu) menu.hidden = true;
            toggle?.classList.remove('is-open');
            toggle?.setAttribute('aria-expanded', 'false');
        });
    };

    const toggle = (button) => {
        const wrap = button.closest('[data-account-menu]');
        const menu = wrap?.querySelector('[data-role-menu]');
        if (!menu) return;
        const willOpen = menu.hidden;
        closeAll();
        menu.hidden = !willOpen;
        button.classList.toggle('is-open', willOpen);
        button.setAttribute('aria-expanded', String(willOpen));
    };

    const switchRole = async (button) => {
        const role = button.dataset.role;
        if (!role) return;
        const label = button.textContent.trim();
        button.disabled = true;
        try {
            const res = await fetch('/api/ho-so/doi-vai-tro', {
                method: 'POST',
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
                body: JSON.stringify({ role })
            });

            if (res.status === 401) {
                location.assign('/login');
                return;
            }

            if (res.ok) {
                location.reload();
                return;
            }

            let message = 'Không đổi được vai trò. Vui lòng thử lại.';
            try {
                const err = await res.json();
                if (err?.message) message = err.message;
            } catch { /* không phải JSON */ }
            window.alert(`${message}${label ? ` (${label})` : ''}`);
        } catch {
            window.alert('Lỗi kết nối. Vui lòng kiểm tra mạng và thử lại.');
        } finally {
            button.disabled = false;
        }
    };

    const init = () => {
        if (bound) return;
        document.addEventListener('click', (event) => {
            const toggleButton = event.target.closest?.('[data-action="toggle-roles"]');
            if (toggleButton) {
                toggle(toggleButton);
                return;
            }

            const roleButton = event.target.closest?.('[data-action="switch-role"]');
            if (roleButton) {
                void switchRole(roleButton);
                return;
            }

            if (!event.target.closest?.('[data-account-menu]')) closeAll();
        });
        bound = true;
    };

    init();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', closeAll);
})();
