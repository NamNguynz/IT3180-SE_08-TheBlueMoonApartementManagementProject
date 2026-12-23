// Trang Bảo trì riêng: số dư quỹ theo tòa, ghi phiếu chi và xuất Excel.
(() => {
    const root = () => document.getElementById('maintenancePage');
    const el = (id) => document.getElementById(id);

    const money = (value) => Number(value ?? 0).toLocaleString('vi-VN') + ' đ';

    const formatDate = (value) => {
        if (!value) return '—';
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) return String(value).slice(0, 10);
        return new Intl.DateTimeFormat('vi-VN', {
            timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric'
        }).format(date);
    };

    const showAlert = (message, ok) => {
        const box = el('mtAlert');
        if (!box) return;
        box.className = 'alert' + (ok ? ' alert-success' : '');
        box.textContent = message;
        box.hidden = false;
    };

    const api = async (url, options = {}) => {
        const headers = { Accept: 'application/json' };
        let body = options.body;
        if (body && !(body instanceof FormData)) {
            headers['Content-Type'] = 'application/json';
            body = JSON.stringify(body);
        }

        const res = await fetch(url, {
            method: options.method || 'GET',
            credentials: 'same-origin',
            headers,
            body
        });
        if (res.status === 401) {
            window.redirectToLogin?.();
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await res.json(); } catch { /* file hoặc không có body */ }
        return { ok: res.ok, status: res.status, data };
    };

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        if (className) td.className = className;
        return td;
    };

    // ---- Quỹ ----

    const loadOverview = async () => {
        const result = await api('/api/bao-tri/quy');
        if (result.status === 401 || !result.ok) {
            if (result.status !== 401) showAlert(result.data?.message || 'Không tải được số liệu quỹ.', false);
            return;
        }

        const data = result.data;
        el('mtTotalDue').textContent = money(data.totalDue);
        el('mtTotalCollected').textContent = money(data.totalCollected);
        el('mtTotalSpent').textContent = money(data.totalSpent);
        const balance = el('mtTotalBalance');
        balance.textContent = money(data.totalBalance);
        balance.classList.toggle('is-danger', Number(data.totalBalance) < 0);

        const funds = data.funds ?? [];
        el('mtFundEmpty').hidden = funds.length > 0;
        el('mtFundBody').replaceChildren(...funds.map((fund) => {
            const tr = document.createElement('tr');
            tr.append(
                cell(fund.fundName),
                cell(money(fund.due), 'num'),
                cell(money(fund.collected), 'num'),
                cell(money(fund.spent), 'num'),
                cell(money(fund.balance), 'num'),
                cell(String(fund.expenseCount), 'num'));
            return tr;
        }));
    };

    // ---- Phiếu chi ----

    const loadExpenses = async () => {
        const result = await api('/api/bao-tri/chi');
        if (result.status === 401 || !result.ok) return;

        const expenses = result.data ?? [];
        el('mtExpenseEmpty').hidden = expenses.length > 0;
        el('mtExpenseBody').replaceChildren(...expenses.map((expense) => {
            const tr = document.createElement('tr');
            const proof = document.createElement('td');
            if (expense.proofImageUrl) {
                const link = document.createElement('a');
                link.href = expense.proofImageUrl;
                link.target = '_blank';
                link.rel = 'noopener';
                link.textContent = 'Xem ảnh';
                proof.append(link);
            } else {
                proof.textContent = '—';
            }
            tr.append(
                cell(formatDate(expense.spentAt)),
                cell(expense.fundName),
                cell(money(expense.amount), 'num'),
                cell(expense.description),
                cell(expense.vendorName || '—'),
                cell(expense.recordedBy),
                proof);
            return tr;
        }));
    };

    const loadBuildings = async () => {
        const select = el('mtBuildingSelect');
        if (!select || select.dataset.loaded) return;
        select.dataset.loaded = '1';

        const result = await api('/api/toa-nha');
        if (!result.ok) return;
        (result.body ?? result.data ?? []).forEach((building) => {
            const option = document.createElement('option');
            option.value = String(building.id);
            option.textContent = building.name;
            select.append(option);
        });
    };

    // ---- Thao tác ----

    const onSubmit = async (event) => {
        if (event.target.id !== 'mtExpenseForm') return;
        event.preventDefault();

        const form = event.target;
        if (!form.reportValidity()) return;

        const button = form.querySelector('button[type="submit"]');
        if (button) button.disabled = true;
        try {
            const result = await api('/api/bao-tri/chi', { method: 'POST', body: new FormData(form) });
            if (result.status === 401) return;
            if (!result.ok) {
                showAlert(result.data?.message || 'Không ghi được phiếu chi.', false);
                return;
            }
            form.reset();
            if (form.elements.namedItem('spentAt')) {
                form.elements.namedItem('spentAt').value = new Date().toISOString().slice(0, 10);
            }
            showAlert('Đã ghi phiếu chi bảo trì.', true);
            await Promise.all([loadOverview(), loadExpenses()]);
        } catch {
            showAlert('Lỗi kết nối. Vui lòng thử lại.', false);
        } finally {
            if (button) button.disabled = false;
        }
    };

    const onClick = (event) => {
        if (event.target.closest?.('#mtExport')) {
            location.assign('/api/bao-tri/quy/excel');
        }
    };

    let bound = false;
    const init = () => {
        if (!root()) return;
        if (!bound) {
            document.addEventListener('submit', onSubmit);
            document.addEventListener('click', onClick);
            bound = true;
        }
        const date = el('mtExpenseForm')?.elements.namedItem('spentAt');
        if (date && !date.value) date.value = new Date().toISOString().slice(0, 10);
        void loadBuildings();
        void loadOverview();
        void loadExpenses();
    };

    init();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', init);
})();
