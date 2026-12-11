// BQT duyệt yêu cầu liên kết tài khoản cư dân với nhân khẩu.
(() => {
    const el = (id) => document.getElementById(id);

    let items = [];
    let pending = null;

    const showAlert = (message, ok) => {
        const box = el('rcpAlert');
        box.className = 'alert' + (ok ? ' alert-success' : '');
        box.textContent = message;
        box.hidden = false;
    };

    const api = async (url, options = {}) => {
        const headers = { Accept: 'application/json' };
        if (options.body) headers['Content-Type'] = 'application/json';
        const res = await fetch(url, {
            method: options.method || 'GET',
            credentials: 'same-origin',
            headers,
            body: options.body ? JSON.stringify(options.body) : undefined
        });
        if (res.status === 401) {
            location.assign('/login');
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await res.json(); } catch { /* không phải JSON */ }
        return { ok: res.ok, status: res.status, data };
    };

    const formatDate = (value) => value
        ? new Date(value).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' })
        : '—';
    const formatDateTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '—';

    const cell = (text) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        return td;
    };

    const actionButton = (label, action, id, danger = false) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn-link' + (danger ? ' danger' : '');
        button.textContent = label;
        button.dataset.claimAction = action;
        button.dataset.id = String(id);
        return button;
    };

    const render = () => {
        el('rcpEmpty').hidden = items.length > 0;
        el('rcpBody').replaceChildren(...items.map((claim) => {
            const tr = document.createElement('tr');
            const actions = document.createElement('td');
            actions.className = 'row-actions';
            actions.append(
                actionButton('Chấp nhận', 'approve', claim.id),
                actionButton('Từ chối', 'reject', claim.id, true));
            tr.append(
                cell(claim.username),
                cell(claim.householdNumber),
                cell(claim.proposedFullName),
                cell(formatDate(claim.proposedDateOfBirth)),
                cell(formatDateTime(claim.createdAt)),
                cell(claim.note || ''),
                actions);
            return tr;
        }));
    };

    const load = async () => {
        if (!el('rcpBody')) return;
        const result = await api('/api/yeu-cau-cu-dan');
        if (result.status === 401) return;
        if (!result.ok) {
            showAlert(result.data?.message || 'Không tải được danh sách yêu cầu.', false);
            return;
        }
        items = result.data ?? [];
        render();
    };

    const onDialogClose = async () => {
        const dialog = el('rcpDialog');
        const current = pending;
        pending = null;
        if (!current || dialog.returnValue !== 'ok') return;

        const endpoint = current.action === 'approve' ? 'chap-nhan' : 'tu-choi';
        const result = await api(`/api/yeu-cau-cu-dan/${current.claim.id}/${endpoint}`, {
            method: 'POST',
            body: { note: el('rcpNote').value.trim() || null }
        });
        if (result.status === 401) return;
        if (!result.ok) {
            showAlert(result.data?.message || 'Không xử lý được yêu cầu.', false);
            return;
        }
        showAlert(current.action === 'approve' ? 'Đã chấp nhận yêu cầu.' : 'Đã từ chối yêu cầu.', true);
        await load();
    };

    const openDialog = (claim, action) => {
        pending = { claim, action };
        el('rcpDialogTitle').textContent = action === 'approve'
            ? 'Chấp nhận yêu cầu liên kết?'
            : 'Từ chối yêu cầu liên kết?';
        el('rcpDialogMessage').textContent =
            `Tài khoản ${claim.username} · hộ ${claim.householdNumber} · ${claim.proposedFullName}`;
        el('rcpNote').value = '';
        el('rcpConfirm').textContent = action === 'approve' ? 'Chấp nhận' : 'Từ chối';
        el('rcpConfirm').className = action === 'approve' ? 'btn-approve' : 'btn-secondary';

        const dialog = el('rcpDialog');
        dialog.returnValue = '';
        dialog.addEventListener('close', onDialogClose, { once: true });
        dialog.showModal();
    };

    document.addEventListener('click', (event) => {
        const button = event.target.closest?.('[data-claim-action]');
        if (!button) return;
        const claim = items.find((item) => String(item.id) === button.dataset.id);
        if (claim) openDialog(claim, button.dataset.claimAction);
    });

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
