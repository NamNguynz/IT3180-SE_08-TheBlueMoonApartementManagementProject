// Trang Đối soát chuyển khoản (PBI-020). Quy tắc nằm ở ReconciliationService; file này chỉ hiện giao dịch ngân hàng,
// mã thanh toán gần đây và hộp thoại khớp tay / từ chối (bắt buộc ghi lý do), gọi API api/doi-soat.
(() => {
    const rootId = 'reconciliation';
    let transactions = [];
    let periods = [];       // kỳ thu cho ô chọn, tải khi mở hộp thoại khớp lần đầu
    let households = [];    // hộ cho ô chọn
    let current = null;     // { transaction, mode: 'match' | 'reject' }
    // Listener gắn trên document để không mất khi Blazor thay DOM; mountedRoot dùng để nhận ra lần mount mới.
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const inRoot = (node) => Boolean(node && document.getElementById(rootId)?.contains(node));
    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);

    const pad = (n) => String(n).padStart(2, '0');
    const formatMoney = (value) => Number(value).toLocaleString('vi-VN');
    const formatTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '';
    // Giống BillingPeriodLabels.Name: "Phí chung cư 12/2026" hoặc "Thu hộ 12/2026"
    const periodName = (kind, year, month) => `${kind === 'ThuHo' ? 'Thu hộ' : 'Phí chung cư'} ${pad(month)}/${year}`;

    // Nhãn lấy từ datalist (trang sinh ra từ OnlinePaymentLabels.cs)
    const labels = (selector) => Object.fromEntries([...$(selector).options].map((o) => [o.value, o.textContent.trim()]));
    const transactionStatusLabel = (status) => labels('#dsTransactionStatusLabels')[status] ?? status;
    const intentStatusLabel = (status) => labels('#dsIntentStatusLabels')[status] ?? status;
    const badgeClass = (status) => ({
        ChuaKhop: 'badge badge-warn',
        DaKhop: 'badge badge-ok',
        TuChoi: 'badge badge-muted',
        ChoThanhToan: 'badge badge-warn',
        DaThanhToan: 'badge badge-ok',
        HetHan: 'badge badge-muted',
        Huy: 'badge badge-muted'
    })[status] ?? 'badge';

    const showAlert = (message, success = false, selector = '#dsAlert') => {
        const alert = $(selector);
        alert.textContent = message;
        alert.classList.toggle('alert-success', success);
        alert.hidden = false;
        alert.scrollIntoView?.({ behavior: 'smooth', block: 'nearest' });
    };
    const hideAlert = (selector) => { $(selector).hidden = true; };

    const api = async (url, options = {}) => {
        const response = await fetch(url, {
            method: options.method ?? 'GET',
            credentials: 'same-origin',
            headers: {
                Accept: 'application/json',
                ...(options.body ? { 'Content-Type': 'application/json' } : {})
            },
            body: options.body ? JSON.stringify(options.body) : undefined
        });
        if (response.status === 401) {
            window.redirectToLogin();
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try {
            data = await response.json();
        } catch {
            // Phản hồi không có JSON
        }
        return { ok: response.ok, status: response.status, data };
    };

    const messageFor = (response, fallback) => {
        if (response.status === 403) return 'Bạn không có quyền thực hiện thao tác này.';
        return response.data?.message ?? fallback;
    };

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        if (className) td.className = className;
        return td;
    };
    const badge = (status, text) => {
        const span = document.createElement('span');
        span.className = badgeClass(status);
        span.textContent = text;
        return span;
    };
    const button = (text, action, id, className = 'btn-link') => {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = className;
        b.textContent = text;
        b.dataset.action = action;
        b.dataset.id = String(id);
        return b;
    };

    // ---- Giao dịch ----

    const target = (t) => t.householdNumber
        ? `${t.householdNumber}${t.apartmentCode ? ` (${t.apartmentCode})` : ''} · ${periodName(t.periodKind, t.periodYear, t.periodMonth)}`
        : '—';

    const renderTransactions = () => {
        const body = $('#dsTransactions');
        $('#dsEmpty').hidden = transactions.length > 0;
        body.replaceChildren(...transactions.map((t) => {
            const tr = document.createElement('tr');

            const intent = document.createElement('td');
            if (t.intentReference) {
                intent.append(document.createTextNode(`${t.intentReference} · ${formatMoney(t.intentAmount)} đ `),
                    badge(t.intentStatus, intentStatusLabel(t.intentStatus)));
            } else {
                intent.textContent = 'Không tìm thấy mã';
            }

            const status = document.createElement('td');
            status.append(badge(t.status, transactionStatusLabel(t.status)));
            const reason = t.status === 'ChuaKhop' ? t.matchNote : t.reviewNote;
            if (reason) {
                const note = document.createElement('div');
                note.className = 'muted small';
                note.textContent = reason;
                status.append(note);
            }
            if (t.reviewedBy) {
                const by = document.createElement('div');
                by.className = 'muted small';
                by.textContent = `${t.reviewedBy} · ${formatTime(t.reviewedAt)}`;
                status.append(by);
            }

            const actions = document.createElement('td');
            if (t.status === 'ChuaKhop') {
                actions.append(button('Khớp', 'match', t.id, 'btn-approve'), ' ', button('Từ chối', 'reject', t.id));
            } else if (t.receiptNumber) {
                actions.textContent = t.receiptNumber;
            }

            tr.append(
                cell(formatTime(t.receivedAt)),
                cell(formatMoney(t.amount), 'num'),
                cell(t.content),
                intent,
                cell(target(t)),
                status,
                actions);
            return tr;
        }));
    };

    const loadTransactions = async () => {
        const status = $('#dsFilter').elements.namedItem('status').value;
        const response = await api(`/api/doi-soat${status ? `?trangThai=${encodeURIComponent(status)}` : ''}`);
        if (!inRoot($('#dsTransactions'))) return;
        if (!response.ok) {
            if (response.status !== 401) showAlert(messageFor(response, 'Không tải được danh sách giao dịch.'));
            return;
        }
        transactions = response.data ?? [];
        renderTransactions();
    };

    const loadIntents = async () => {
        const response = await api('/api/doi-soat/ma-thanh-toan');
        if (!response.ok || !$('#dsIntents')) return;
        const intents = response.data ?? [];
        $('#dsIntentsEmpty').hidden = intents.length > 0;
        $('#dsIntents').replaceChildren(...intents.map((i) => {
            const tr = document.createElement('tr');
            const status = document.createElement('td');
            status.append(badge(i.status, intentStatusLabel(i.status)));
            tr.append(
                cell(i.reference),
                cell(`${i.householdNumber}${i.apartmentCode ? ` (${i.apartmentCode})` : ''}`),
                cell(periodName(i.kind, i.year, i.month)),
                cell(formatMoney(i.amount), 'num'),
                status,
                cell(`${formatTime(i.createdAt)} · ${i.createdBy}`),
                cell(formatTime(i.expiresAt)),
                cell(i.receiptNumber ?? ''));
            return tr;
        }));
    };

    // ---- Hộp thoại khớp tay / từ chối ----

    const fillSelect = (select, options, selected) => {
        select.replaceChildren(...options.map(({ value, text }) => {
            const option = document.createElement('option');
            option.value = String(value);
            option.textContent = text;
            option.selected = String(value) === String(selected ?? '');
            return option;
        }));
    };

    const loadChoices = async () => {
        if (periods.length > 0 && households.length > 0) return true;
        const [periodResponse, householdResponse] = await Promise.all([
            api('/api/ky-thu'),
            api('/api/ky-thu/ho-gia-dinh')
        ]);
        if (!periodResponse.ok || !householdResponse.ok) {
            showAlert('Không tải được danh sách kỳ thu hoặc hộ.', false, '#dsDialogAlert');
            return false;
        }
        periods = periodResponse.data ?? [];
        households = householdResponse.data ?? [];
        return true;
    };

    const openDialog = async (transaction, mode) => {
        current = { transaction, mode };
        const form = $('#dsForm');
        form.reset();
        hideAlert('#dsDialogAlert');
        $('#dsDialogTitle').textContent = mode === 'match' ? 'Khớp tay giao dịch' : 'Từ chối giao dịch';
        $('#dsSubmit').textContent = mode === 'match' ? 'Khớp và ghi lần nộp' : 'Từ chối giao dịch';
        form.elements.namedItem('note').placeholder = mode === 'match'
            ? 'VD: Đã gọi cư dân xác nhận chuyển thiếu, ghi nhận một phần'
            : 'VD: Không rõ người chuyển, hoàn tiền ngoài hệ thống';
        $('#dsDialogInfo').textContent =
            `Giao dịch #${transaction.id}: ${formatMoney(transaction.amount)} đ, nhận lúc ${formatTime(transaction.receivedAt)}. ` +
            `Nội dung: "${transaction.content}".`;
        $('#dsDialogNote').textContent = transaction.matchNote ? `Lý do chưa khớp: ${transaction.matchNote}` : '';
        form.querySelectorAll('[data-match-only]').forEach((node) => {
            node.hidden = mode !== 'match';
            node.querySelectorAll('select').forEach((select) => { select.disabled = mode !== 'match'; });
        });
        $('#dsDialog').hidden = false;

        if (mode === 'match' && await loadChoices()) {
            // Gợi ý sẵn kỳ và hộ của mã thanh toán tìm thấy trong nội dung (nếu có)
            fillSelect(form.elements.namedItem('billingPeriodId'),
                periods.map((p) => ({ value: p.id, text: periodName(p.kind, p.year, p.month) })),
                transaction.billingPeriodId);
            fillSelect(form.elements.namedItem('householdId'),
                households.map((h) => ({ value: h.householdId, text: `${h.householdNumber} (${h.apartmentCode})` })),
                transaction.householdId);
        }
        form.elements.namedItem('note').focus();
    };

    const closeDialog = () => {
        current = null;
        $('#dsDialog').hidden = true;
    };

    const submitDialog = async (form) => {
        if (!current || !form.reportValidity()) return;
        const note = form.elements.namedItem('note').value.trim();
        if (!note) {
            showAlert('Hãy ghi lý do.', false, '#dsDialogAlert');
            return;
        }
        const { transaction, mode } = current;
        const body = mode === 'match'
            ? {
                billingPeriodId: Number(form.elements.namedItem('billingPeriodId').value),
                householdId: Number(form.elements.namedItem('householdId').value),
                note
            }
            : { note };

        const submit = $('#dsSubmit');
        submit.disabled = true;
        try {
            const response = await api(`/api/doi-soat/${transaction.id}/${mode === 'match' ? 'khop' : 'tu-choi'}`,
                { method: 'POST', body });
            if (!response.ok) {
                if (response.status !== 401) showAlert(messageFor(response, 'Không xử lý được giao dịch.'), false, '#dsDialogAlert');
                return;
            }
            closeDialog();
            showAlert(mode === 'match'
                ? `Đã khớp giao dịch #${transaction.id} và ghi lần nộp ${response.data.receiptNumber}.`
                : `Đã từ chối giao dịch #${transaction.id}.`, true);
            await Promise.all([loadTransactions(), loadIntents()]);
        } finally {
            submit.disabled = false;
        }
    };

    // ---- Sự kiện ----

    const onClick = (event) => {
        if (!inRoot(event.target)) return;
        const action = event.target.closest('[data-action]')?.dataset.action;
        if (action === 'close' || event.target.id === 'dsDialog') {
            closeDialog();
            return;
        }
        if (action === 'match' || action === 'reject') {
            const id = Number(event.target.closest('[data-action]').dataset.id);
            const transaction = transactions.find((t) => t.id === id);
            if (transaction) void openDialog(transaction, action);
        }
    };

    const onSubmit = (event) => {
        if (!inRoot(event.target)) return;
        if (event.target.id === 'dsFilter') {
            event.preventDefault();
            hideAlert('#dsAlert');
            void loadTransactions();
        } else if (event.target.id === 'dsForm') {
            event.preventDefault();
            void submitDialog(event.target);
        }
    };

    const onChange = (event) => {
        if (inRoot(event.target) && event.target.closest('#dsFilter')) void loadTransactions();
    };

    const init = () => {
        const root = document.getElementById(rootId);
        if (!root) return;
        if (root !== mountedRoot) {
            mountedRoot = root;
            transactions = [];
            periods = [];
            households = [];
            current = null;
        }
        if (!bound) {
            document.addEventListener('click', onClick);
            document.addEventListener('submit', onSubmit);
            document.addEventListener('change', onChange);
            bound = true;
        }
        void loadTransactions();
        void loadIntents();
    };

    // Dự phòng: enhancedload không bắt được trường hợp Blazor thay DOM lúc SSR -> interactive.
    const observeRootChanges = () => {
        if (rootObserver) return;
        rootObserver = new MutationObserver(() => {
            const currentRoot = document.getElementById(rootId);
            if (currentRoot && currentRoot !== mountedRoot) init();
        });
        rootObserver.observe(document.documentElement, { childList: true, subtree: true });
    };

    init();
    if (window.Blazor?.addEventListener) {
        window.Blazor.addEventListener('enhancedload', init);
    }
    observeRootChanges();
})();
