// Trang ngân hàng demo (PBI-020): hiện thông tin chuyển khoản điền sẵn của mã thanh toán và giả lập các kiểu chuyển khoản.
// Mọi quyết định khớp nằm ở server (TransactionMatcher); file này chỉ gọi api/ngan-hang-demo và hiện kết quả.
(() => {
    const rootId = 'demoBank';
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const root = () => document.getElementById(rootId);
    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);
    const reference = () => root()?.dataset.reference ?? '';

    const formatMoney = (value) => `${Number(value).toLocaleString('vi-VN')} đ`;
    const formatTime = (value) => new Date(value).toLocaleString('vi-VN',
        { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
    const statusLabel = (status) =>
        Object.fromEntries([...$('#dbIntentStatusLabels').options].map((o) => [o.value, o.textContent.trim()]))[status] ?? status;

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

    const setButtonsDisabled = (disabled) => {
        root()?.querySelectorAll('[data-kind]').forEach((button) => { button.disabled = disabled; });
    };

    const showAlert = (message) => {
        const alert = $('#dbAlert');
        alert.textContent = message;
        alert.hidden = false;
    };

    const showResult = (outcome, message) => {
        const box = $('#dbResult');
        box.textContent = message;
        box.dataset.outcome = outcome;
        box.hidden = false;
    };

    const loadIntent = async () => {
        const response = await api(`/api/ngan-hang-demo/${encodeURIComponent(reference())}`);
        if (!root() || response.status === 401) return;
        if (!response.ok) {
            showAlert(response.data?.message ?? 'Không tải được thông tin chuyển khoản.');
            $('#dbAccountName').textContent = '';
            setButtonsDisabled(true);
            return;
        }
        const intent = response.data;
        $('#dbAccountName').textContent = intent.accountName;
        $('#dbAccountNumber').textContent = `${intent.accountNumber} · ${intent.bankName}`;
        $('#dbAmount').textContent = formatMoney(intent.amount);
        $('#dbContent').textContent = intent.transferContent;
        $('#dbStatus').textContent = intent.status === 'ChoThanhToan'
            ? `${intent.reference} · ${statusLabel(intent.status)} (hết hạn lúc ${formatTime(intent.expiresAt)})`
            : `${intent.reference} · ${statusLabel(intent.status)}`;
        // Ngân hàng không biết mã đã hết hạn hay đã dùng, nên vẫn cho chuyển để thử các trường hợp vào hàng đợi
        setButtonsDisabled(false);
    };

    const transfer = async (kind) => {
        setButtonsDisabled(true);
        try {
            const response = await api(`/api/ngan-hang-demo/${encodeURIComponent(reference())}/chuyen-khoan`,
                { method: 'POST', body: { kind } });
            if (response.status === 401) return;
            if (!response.ok) {
                showResult('error', response.data?.message ?? 'Không thực hiện được chuyển khoản.');
                return;
            }
            showResult(response.data.outcome, response.data.message);
            await loadIntent();
        } finally {
            if (root()) setButtonsDisabled(false);
        }
    };

    const onClick = (event) => {
        const button = event.target.closest?.('[data-kind]');
        if (!button || !root()?.contains(button)) return;
        void transfer(button.dataset.kind);
    };

    const init = () => {
        const current = root();
        if (!current) return;
        if (current !== mountedRoot) mountedRoot = current;
        if (!bound) {
            document.addEventListener('click', onClick);
            bound = true;
        }
        void loadIntent();
    };

    const observeRootChanges = () => {
        if (rootObserver) return;
        rootObserver = new MutationObserver(() => {
            const current = root();
            if (current && current !== mountedRoot) init();
        });
        rootObserver.observe(document.documentElement, { childList: true, subtree: true });
    };

    init();
    if (window.Blazor?.addEventListener) {
        window.Blazor.addEventListener('enhancedload', init);
    }
    observeRootChanges();
})();
