(() => {
    if (window.__profileBound) return;
    window.__profileBound = true;

    const el = (id) => document.getElementById(id);

    const showAlert = (message, ok) => {
        const box = el('pwAlert');
        box.className = 'alert' + (ok ? ' alert-success' : '');
        box.textContent = message;
        box.hidden = false;
    };

    const onSubmit = async (e) => {
        if (e.target.id !== 'passwordForm') return;
        e.preventDefault();

        const form = e.target;
        const current = form.elements.namedItem('current').value;
        const next = form.elements.namedItem('next').value;
        const confirm = form.elements.namedItem('confirm').value;
        const btn = form.querySelector('button[type="submit"]');

        if (next !== confirm) {
            showAlert('Mật khẩu nhập lại không khớp.', false);
            return;
        }

        btn.disabled = true;
        try {
            const res = await fetch('/api/ho-so/doi-mat-khau', {
                method: 'POST',
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
                body: JSON.stringify({ currentPassword: current, newPassword: next })
            });

            if (res.status === 401) {
                window.redirectToLogin();
                return;
            }

            if (res.ok) {
                form.reset();
                showAlert('Đã đổi mật khẩu. Đang chuyển đến trang chủ...', true);
                setTimeout(() => location.assign('/'), 800);
                return;
            }

            let message = 'Không đổi được mật khẩu. Vui lòng thử lại.';
            try {
                const err = await res.json();
                if (err?.message) message = err.message;
            } catch { /* không phải JSON */ }
            showAlert(message, false);
        } catch {
            showAlert('Lỗi kết nối. Vui lòng kiểm tra mạng và thử lại.', false);
        } finally {
            btn.disabled = false;
        }
    };

    document.addEventListener('submit', onSubmit);

    // Ngày tạo tài khoản do API trả về; trang Hồ sơ không đọc DbContext trực tiếp.
    const loadProfileInfo = async () => {
        const target = el('profileCreatedAt');
        if (!target) return;

        try {
            const res = await fetch('/api/ho-so/thong-tin', {
                credentials: 'same-origin',
                headers: { 'Accept': 'application/json' }
            });
            if (res.status === 401) {
                window.redirectToLogin();
                return;
            }
            if (!res.ok) return;

            const data = await res.json();
            if (data.createdAt) {
                target.textContent = new Date(data.createdAt).toLocaleDateString('vi-VN', {
                    day: '2-digit', month: '2-digit', year: 'numeric'
                });
            }
            const phone = el('profilePhone');
            if (phone) phone.textContent = data.phoneNumber || '—';
            const email = el('profileEmail');
            if (email) email.textContent = data.email || '—';
        } catch {
            // Giữ dấu "—" nếu lỗi mạng
        }
    };
    loadProfileInfo();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', loadProfileInfo);

    const showProfileAlert = (message, ok) => {
        const box = el('profileAlert');
        if (!box) return;
        box.className = 'alert' + (ok ? ' alert-success' : '');
        box.textContent = message;
        box.hidden = false;
    };

    const addResident = async (button) => {
        button.disabled = true;
        try {
            const res = await fetch('/api/ho-so/them-cu-dan', {
                method: 'POST',
                credentials: 'same-origin',
                headers: { 'Accept': 'application/json' }
            });

            if (res.status === 401) {
                window.redirectToLogin();
                return;
            }

            if (res.ok) {
                showProfileAlert('Đã thêm vai trò Cư dân. Đang tải lại trang...', true);
                setTimeout(() => location.reload(), 600);
                return;
            }

            let message = 'Không thêm được vai trò Cư dân.';
            try {
                const err = await res.json();
                if (err?.message) message = err.message;
            } catch { /* không phải JSON */ }
            showProfileAlert(message, false);
        } catch {
            showProfileAlert('Lỗi kết nối. Vui lòng kiểm tra mạng và thử lại.', false);
        } finally {
            button.disabled = false;
        }
    };

    document.addEventListener('click', (e) => {
        const button = e.target.closest?.('#addResidentRole');
        if (button) void addResident(button);
    });

    // Chuyển tab "Thông tin cá nhân" / "Đổi mật khẩu" trong trang hồ sơ.
    const activateTab = (name) => {
        document.querySelectorAll('[data-profile-tab]').forEach((button) => {
            const active = button.dataset.profileTab === name;
            button.classList.toggle('is-active', active);
            button.setAttribute('aria-selected', active ? 'true' : 'false');
        });
        document.querySelectorAll('.profile-page .tab-panel').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === name);
        });
    };

    document.addEventListener('click', (e) => {
        const tab = e.target.closest?.('[data-profile-tab]');
        if (tab) activateTab(tab.dataset.profileTab);
    });
})();