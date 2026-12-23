(() => {
    const ROLE_LABEL = { BQT: 'Ban Quản Trị', KE_TOAN: 'Kế Toán', CU_DAN: 'Cư Dân' };
    const ENDPOINT = { disable: 'vo-hieu-hoa', enable: 'kich-hoat', unlock: 'mo-khoa', reset: 'cap-lai-mat-khau' };

    const el = (id) => document.getElementById(id);
    let accounts = [];
    let accPage = 1;
    let accPageSize = 10;
    let roleTarget = null;

    const showAlert = (message, ok) => {
        const box = el('accAlert');
        box.className = 'alert' + (ok ? ' alert-success' : '');
        box.textContent = message;
        box.hidden = false;
    };

    const askConfirm = (message, okLabel) => {
        const dialog = el('accConfirmDialog');
        if (!dialog || typeof dialog.showModal !== 'function') {
            // Trình duyệt cũ: vẫn dùng hộp thoại mặc định.
            return Promise.resolve(window.confirm(message));
        }

        el('accConfirmMessage').textContent = message;
        if (okLabel) el('accConfirmOk').textContent = okLabel;
        dialog.returnValue = '';
        dialog.showModal();

        return new Promise((resolve) => {
            const onClose = () => {
                dialog.removeEventListener('close', onClose);
                resolve(dialog.returnValue === 'ok');
            };
            dialog.addEventListener('close', onClose);
        });
    };

    const api = async (url, options = {}) => {
        const headers = { 'Accept': 'application/json' };
        if (options.body) headers['Content-Type'] = 'application/json';

        const res = await fetch(url, {
            method: options.method || 'GET',
            credentials: 'same-origin',
            headers,
            body: options.body ? JSON.stringify(options.body) : undefined
        });

        if (res.status === 401) {
            window.redirectToLogin();
            return { ok: false, status: 401, data: null };
        }

        let data = null;
        try { data = await res.json(); } catch { /* 204 hoặc không phải JSON */ }
        return { ok: res.ok, status: res.status, data };
    };

    const formatTime = (iso) =>
        new Date(iso).toLocaleString('vi-VN', {
            day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit'
        });

    const isLocked = (a) => a.lockedUntil && new Date(a.lockedUntil) > new Date();

    const showTemp = (username, password) => {
        el('tempUser').textContent = username;
        el('tempValue').textContent = password;
        el('tempBox').hidden = false;
    };

    const makeBtn = (label, action, id, extraClass = '') => {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = `btn-link ${extraClass}`.trim();
        b.textContent = label;
        b.dataset.action = action;
        b.dataset.id = id;
        return b;
    };

    const renderRow = (a, ownerName) => {
        const tr = document.createElement('tr');

        const text = (value, cls) => {
            const td = document.createElement('td');
            if (cls) td.className = cls;
            td.textContent = value;
            return td;
        };

        tr.appendChild(text(a.username));
        tr.appendChild(text(a.fullName?.trim() || 'Unnamed'));

        const roleTd = document.createElement('td');
        const roles = a.roles?.length ? a.roles : [a.role];
        const roleWrap = document.createElement('span');
        roleWrap.className = 'role-badges';
        roles.forEach((role) => {
            const roleBadge = document.createElement('span');
            roleBadge.className = 'badge';
            roleBadge.textContent = ROLE_LABEL[role] ?? role;
            roleWrap.appendChild(roleBadge);
        });
        roleTd.appendChild(roleWrap);
        tr.appendChild(roleTd);

        tr.appendChild(text(ownerName ?? '—'));

        const statusTd = document.createElement('td');
        const statusBadge = document.createElement('span');
        if (!a.isActive) {
            statusBadge.className = 'badge badge-muted';
            statusBadge.textContent = 'Vô hiệu hóa';
        } else if (isLocked(a)) {
            statusBadge.className = 'badge badge-warn';
            statusBadge.textContent = `Khóa đến ${formatTime(a.lockedUntil)}`;
        } else {
            statusBadge.className = 'badge badge-ok';
            statusBadge.textContent = 'Đang hoạt động';
        }
        statusTd.appendChild(statusBadge);
        tr.appendChild(statusTd);

        const actionTd = document.createElement('td');
        if (a.canManage) {
            const wrap = document.createElement('div');
            wrap.className = 'row-actions';
            if (a.isActive) wrap.appendChild(makeBtn('Vô hiệu hóa', 'disable', a.id, 'danger'));
            else wrap.appendChild(makeBtn('Kích hoạt', 'enable', a.id));
            if (isLocked(a)) wrap.appendChild(makeBtn('Mở khóa', 'unlock', a.id));
            wrap.appendChild(makeBtn('Cấp lại mật khẩu', 'reset', a.id));
            wrap.appendChild(makeBtn('Phân quyền', 'open-roles', a.id));
            actionTd.appendChild(wrap);
        } else {
            actionTd.textContent = '—';
        }
        tr.appendChild(actionTd);

        return tr;
    };

    const render = () => {
        const form = el('accFilter');
        const q = form.elements.namedItem('q').value.trim().toLowerCase();
        const role = form.elements.namedItem('role').value;
        const status = form.elements.namedItem('status').value;

        const names = new Map(accounts.map((a) => [a.id, a.username]));

        const list = accounts.filter((a) =>
            (!q || a.username.toLowerCase().includes(q) || (a.fullName ?? '').toLowerCase().includes(q)) &&
            (!role || (a.roles ?? [a.role]).includes(role)) &&
            (!status || (status === 'active' ? a.isActive : !a.isActive))
        );

        // Đồng bộ với select trên DOM: sau enhanced navigation select SSR quay về mặc định 10.
        const sizeSelect = el('accPageSize');
        if (sizeSelect) accPageSize = Number(sizeSelect.value) || 10;

        const totalPages = Math.max(1, Math.ceil(list.length / accPageSize));
        accPage = Math.min(Math.max(1, accPage), totalPages);
        const pageItems = list.slice((accPage - 1) * accPageSize, accPage * accPageSize);

        el('accLoading').hidden = true;
        el('accBody').replaceChildren(...pageItems.map((a) => renderRow(a, names.get(a.grantedById))));
        el('accEmpty').hidden = list.length > 0;
        el('accTable').hidden = list.length === 0;

        el('accPager').hidden = list.length === 0;
        el('accPageInfo').textContent = `Trang ${accPage} / ${totalPages} (${list.length} bản ghi)`;

        const prev = el('accPrev');
        const next = el('accNext');
        prev.disabled = accPage <= 1;
        prev.dataset.page = accPage - 1;
        next.disabled = accPage >= totalPages;
        next.dataset.page = accPage + 1;
    };

    const load = async () => {
        const r = await api('/api/tai-khoan');
        if (r.status === 401) return;

        if (!r.ok) {
            el('accLoading').hidden = true;
            showAlert(r.data?.message || 'Không tải được danh sách.', false);
            return;
        }

        accounts = r.data ?? [];
        render();
    };

    const roleHint = (message, error = false) => {
        const hint = el('accRoleHint');
        if (!hint) return;
        hint.textContent = message;
        hint.classList.toggle('field-error', error);
    };

    const rolesOf = (account) => account.roles?.length ? account.roles : [account.role];

    const openRoleDialog = (account) => {
        const dialog = el('accRoleDialog');
        const form = el('accRoleForm');
        if (!dialog || !form) return;

        roleTarget = account;
        el('accRoleUser').textContent = `${account.username} (${account.fullName?.trim() || 'Unnamed'})`;
        const current = rolesOf(account);
        form.querySelectorAll('input[name="role"]').forEach((input) => {
            input.checked = current.includes(input.value);
        });
        roleHint('Bỏ chọn để thu hồi vai trò. Tài khoản phải còn ít nhất một vai trò.');

        if (typeof dialog.showModal === 'function') dialog.showModal();
        else dialog.setAttribute('open', '');
    };

    const closeRoleDialog = () => {
        const dialog = el('accRoleDialog');
        if (!dialog) return;
        if (dialog.open) dialog.close();
        else dialog.removeAttribute('open');
        roleTarget = null;
    };

    const saveRoles = async (form) => {
        if (!roleTarget) return;

        const selected = [...form.querySelectorAll('input[name="role"]:checked')].map((input) => input.value);
        if (selected.length === 0) {
            roleHint('Tài khoản phải còn ít nhất một vai trò.', true);
            return;
        }

        const current = rolesOf(roleTarget);
        const grant = selected.filter((role) => !current.includes(role));
        const revoke = current.filter((role) => !selected.includes(role));
        if (grant.length === 0 && revoke.length === 0) {
            closeRoleDialog();
            return;
        }

        const save = el('accRoleSave');
        save.disabled = true;
        try {
            for (const role of grant) {
                const r = await api(`/api/tai-khoan/${roleTarget.id}/cap-quyen`, {
                    method: 'POST',
                    body: { role }
                });
                if (r.status === 401) return;
                if (!r.ok) {
                    roleHint(r.data?.message || `Không cấp được vai trò ${ROLE_LABEL[role] ?? role}.`, true);
                    return;
                }
            }

            for (const role of revoke) {
                const r = await api(`/api/tai-khoan/${roleTarget.id}/xoa-quyen`, {
                    method: 'POST',
                    body: { role }
                });
                if (r.status === 401) return;
                if (!r.ok) {
                    roleHint(r.data?.message || `Không thu hồi được vai trò ${ROLE_LABEL[role] ?? role}.`, true);
                    return;
                }
            }

            closeRoleDialog();
            showAlert('Đã cập nhật vai trò tài khoản.', true);
            await load();
        } catch {
            roleHint('Lỗi kết nối. Vui lòng thử lại.', true);
        } finally {
            save.disabled = false;
        }
    };

    const onAction = async (btn) => {
        const { action, id } = btn.dataset;
        const acc = accounts.find((a) => String(a.id) === id);

        if (action === 'disable') {
            const ok = await askConfirm(`Vô hiệu hóa tài khoản ${acc?.username}?`, 'Vô hiệu hóa');
            if (!ok) return;
        }
        if (action === 'reset') {
            const ok = await askConfirm(
                `Cấp lại mật khẩu cho ${acc?.username}? Mật khẩu cũ sẽ không dùng được nữa.`,
                'Cấp lại'
            );
            if (!ok) return;
        }

        btn.disabled = true;
        try {
            const r = await api(`/api/tai-khoan/${id}/${ENDPOINT[action]}`, { method: 'POST' });
            if (r.status === 401) return;

            if (!r.ok) {
                showAlert(r.data?.message || 'Thao tác thất bại.', false);
                return;
            }

            if (r.data?.tempPassword) showTemp(acc.username, r.data.tempPassword);
            showAlert('Đã thực hiện thao tác.', true);
            await load();
        } catch {
            showAlert('Lỗi kết nối. Vui lòng thử lại.', false);
        } finally {
            btn.disabled = false;
        }
    };

    const onCreate = async (form) => {
        const body = {
            username: form.elements.namedItem('username').value.trim(),
            fullName: form.elements.namedItem('fullName').value.trim(),
            role: form.elements.namedItem('role')?.value || 'CU_DAN',
            residentId: Number(form.elements.namedItem('residentId')?.value) || null
        };

        try {
            const r = await api('/api/tai-khoan', { method: 'POST', body });
            if (r.status === 401) return;

            if (!r.ok) {
                showAlert(r.data?.message || 'Không tạo được tài khoản.', false);
                return;
            }

            form.reset();
            showTemp(body.username, r.data.tempPassword);
            showAlert('Đã tạo tài khoản.', true);
            await load();
            await loadUnlinkedResidents();
        } catch {
            showAlert('Lỗi kết nối. Vui lòng thử lại.', false);
        }
    };

    const onClick = (e) => {
        const pageBtn = e.target.closest?.('#accPrev, #accNext');
        if (pageBtn && !pageBtn.disabled) {
            accPage = Number(pageBtn.dataset.page);
            render();
            return;
        }

        const actionBtn = e.target.closest?.('[data-action]');
        if (actionBtn) {
            if (actionBtn.dataset.action === 'open-roles') {
                const account = accounts.find((a) => String(a.id) === actionBtn.dataset.id);
                if (account) openRoleDialog(account);
                return;
            }
            if (actionBtn.dataset.action === 'close-roles') {
                closeRoleDialog();
                return;
            }
            return onAction(actionBtn);
        }

        if (e.target.closest?.('#tempCopy')) {
            navigator.clipboard?.writeText(el('tempValue').textContent);
            return;
        }

        if (e.target.closest?.('#tempClose')) el('tempBox').hidden = true;
    };

    const onSubmit = (e) => {
        if (e.target.id === 'createForm') {
            e.preventDefault();
            return onCreate(e.target);
        }
        if (e.target.id === 'accRoleForm') {
            e.preventDefault();
            return saveRoles(e.target);
        }
        if (e.target.id === 'accFilter') e.preventDefault();
    };

    const onFilterChange = (e) => {
        if (e.target.id === 'accPageSize') {
            // select vừa phát input vừa phát change: chỉ xử lý change để không render hai lần
            if (e.type !== 'change') return;
            accPageSize = Number(el('accPageSize').value) || 10;
            accPage = 1;
            render();
            return;
        }
        if (e.target.closest?.('#accFilter')) {
            accPage = 1;
            render();
        }
    };

    // Ô chọn hồ sơ nhân khẩu khi tạo tài khoản: chỉ những nhân khẩu chưa có tài khoản.
    const loadUnlinkedResidents = async () => {
        const select = el('createResidentSelect');
        if (!select) return;
        const r = await api('/api/tai-khoan/nhan-khau-chua-lien-ket');
        if (!r.ok) return;
        select.replaceChildren(
            new Option('Không liên kết', ''),
            ...(r.data ?? []).map((x) => new Option(`${x.fullName} · ${x.householdNumber}`, String(x.id))));
    };

    const init = () => {
        if (!el('accBody')) return;

        if (!window.__accBound) {
            document.addEventListener('click', onClick);
            document.addEventListener('submit', onSubmit);
            document.addEventListener('input', onFilterChange);
            document.addEventListener('change', onFilterChange);
            window.__accBound = true;
        }

        load();
        loadUnlinkedResidents();
    };

    init();

    if (window.Blazor?.addEventListener) {
        window.Blazor.addEventListener('enhancedload', init);
    }
})();