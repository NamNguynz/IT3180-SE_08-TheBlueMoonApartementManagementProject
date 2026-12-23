// Trang Chứng từ thu phí (PBI-021). Số liệu và mẫu PDF nằm ở FeeDocumentService / FeeDocumentPdf; file này chỉ chọn kỳ,
// hiện các hộ và biên nhận của kỳ, tải PDF, gửi giấy báo lên cổng cư dân, gọi API api/chung-tu.
(() => {
    const rootId = 'feeDocuments';
    let periods = [];
    let view = null;          // dữ liệu kỳ đang xem (FeeDocumentPeriodResponse)
    let loadRequest = 0;      // lượt tải mới nhất: phản hồi của lượt cũ (đã chọn kỳ khác) bị bỏ qua
    let busy = false;
    // Phân trang tại chỗ của hai bảng: cả kỳ vẫn tải đủ để gửi giấy báo/tải cả file, bảng chỉ hiện từng trang.
    const PAGE_SIZE = 10;
    let householdPage = 1;
    let receiptPage = 1;
    // Listener gắn trên document để không mất khi Blazor thay DOM; mountedRoot dùng để nhận ra lần mount mới.
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const inRoot = (node) => Boolean(node && document.getElementById(rootId)?.contains(node));
    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);

    const pad = (n) => String(n).padStart(2, '0');
    const formatMoney = (value) => Number(value).toLocaleString('vi-VN');
    const formatDate = (iso) => {
        if (!iso) return '';
        const date = new Date(iso);
        if (Number.isNaN(date.getTime())) {
            const [y, m, d] = String(iso).slice(0, 10).split('-');
            return `${d}/${m}/${y}`;
        }
        return new Intl.DateTimeFormat('vi-VN', {
            timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric'
        }).format(date);
    };
    const formatTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '';
    // Giống BillingPeriodLabels.Name: "Phí chung cư 12/2026" hoặc "Thu hộ 12/2026"
    const periodName = (period) => `${period.kind === 'ThuHo' ? 'Thu hộ' : 'Phí chung cư'} ${pad(period.month)}/${period.year}`;

    // Nhãn lấy từ datalist (trang sinh ra từ PaymentLabels.cs)
    const labels = (selector) => Object.fromEntries([...($(selector)?.options ?? [])].map((o) => [o.value, o.textContent.trim()]));
    const badgeClass = (status) =>
        status === 'DaNopDu' ? 'badge badge-ok' : status === 'NopMotPhan' ? 'badge badge-warn' : 'badge badge-muted';

    const showAlert = (message, success = false) => {
        const alert = $('#fdAlert');
        if (!alert) return;
        alert.textContent = message;
        alert.classList.toggle('alert-success', success);
        alert.hidden = false;
        alert.scrollIntoView?.({ behavior: 'smooth', block: 'nearest' });
    };
    const hideAlert = () => {
        const alert = $('#fdAlert');
        if (alert) alert.hidden = true;
    };

    const api = async (url, options = {}) => {
        const response = await fetch(url, {
            method: options.method ?? 'GET',
            credentials: 'same-origin',
            headers: { Accept: 'application/json' }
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

    // Tải PDF: lấy file qua fetch để báo lỗi rõ ràng (hết phiên, không có quyền...) thay vì mở trang JSON lỗi
    const downloadPdf = async (url, fallbackName) => {
        const response = await fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/pdf' } });
        if (response.status === 401) {
            window.redirectToLogin();
            return false;
        }
        if (!response.ok) {
            let data = null;
            try { data = await response.json(); } catch { /* bỏ qua */ }
            showAlert(messageFor({ status: response.status, data }, 'Không tải được file PDF.'));
            return false;
        }
        const blob = await response.blob();
        const objectUrl = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = objectUrl;
        const match = (response.headers.get('content-disposition') ?? '').match(/filename="?([^";]+)"?/i);
        link.download = match?.[1] ?? fallbackName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
        return true;
    };

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        if (className) td.className = className;
        return td;
    };

    const actionButton = (text, attributes) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn-link';
        button.textContent = text;
        Object.entries(attributes).forEach(([key, value]) => { button.dataset[key] = String(value); });
        return button;
    };

    // ---- Hiện dữ liệu ----

    const pageOf = (items, page) => {
        const pageCount = Math.max(1, Math.ceil(items.length / PAGE_SIZE));
        const current = Math.min(Math.max(1, page), pageCount);
        return { rows: items.slice((current - 1) * PAGE_SIZE, current * PAGE_SIZE), current, pageCount };
    };

    const render = () => {
        const statusLabels = labels('#fdStatusLabels');
        const methodLabels = labels('#fdMethodLabels');
        const households = view?.households ?? [];
        const receipts = view?.receipts ?? [];
        const sentCount = households.filter((h) => h.noticeSentAt).length;

        $('#fdHouseholdCount').textContent = String(households.length);
        $('#fdSentCount').textContent = `${sentCount}/${households.length}`;
        $('#fdReceiptCount').textContent = String(receipts.length);

        const householdsPage = pageOf(households, householdPage);
        householdPage = householdsPage.current;
        $('#fdHouseholdsPager').hidden = households.length <= PAGE_SIZE;
        $('#fdHouseholdsPageInfo').textContent =
            `Trang ${householdsPage.current}/${householdsPage.pageCount} · ${households.length} hộ`;
        $('#fdHouseholdsPrev').disabled = householdsPage.current <= 1;
        $('#fdHouseholdsNext').disabled = householdsPage.current >= householdsPage.pageCount;

        $('#fdHouseholds').replaceChildren(...householdsPage.rows.map((h) => {
            const tr = document.createElement('tr');
            const status = document.createElement('td');
            const badge = document.createElement('span');
            badge.className = badgeClass(h.status);
            badge.textContent = statusLabels[h.status] ?? h.status;
            status.append(badge);
            const actions = document.createElement('td');
            actions.append(actionButton('Giấy báo PDF', { action: 'notice', householdId: h.householdId }));
            tr.append(
                cell(h.apartmentCode), cell(h.building), cell(h.householdNumber),
                cell(formatMoney(h.amountDue), 'num'), cell(formatMoney(h.amountPaid), 'num'), cell(formatMoney(h.remaining), 'num'),
                status, cell(h.noticeSentAt ? formatTime(h.noticeSentAt) : 'Chưa gửi'), actions);
            return tr;
        }));
        $('#fdHouseholdsEmpty').hidden = households.length > 0;

        const receiptsPage = pageOf(receipts, receiptPage);
        receiptPage = receiptsPage.current;
        $('#fdReceiptsPager').hidden = receipts.length <= PAGE_SIZE;
        $('#fdReceiptsPageInfo').textContent =
            `Trang ${receiptsPage.current}/${receiptsPage.pageCount} · ${receipts.length} biên nhận`;
        $('#fdReceiptsPrev').disabled = receiptsPage.current <= 1;
        $('#fdReceiptsNext').disabled = receiptsPage.current >= receiptsPage.pageCount;

        $('#fdReceipts').replaceChildren(...receiptsPage.rows.map((r) => {
            const tr = document.createElement('tr');
            const actions = document.createElement('td');
            actions.append(actionButton('Biên nhận PDF', { action: 'receipt', paymentId: r.paymentId, receiptNumber: r.receiptNumber }));
            tr.append(
                cell(r.receiptNumber), cell(r.apartmentCode), cell(r.householdNumber), cell(formatMoney(r.amount), 'num'),
                cell(formatDate(r.paidAt)), cell(methodLabels[r.method] ?? r.method), actions);
            return tr;
        }));
        $('#fdReceiptsEmpty').hidden = receipts.length > 0;

        const hasHouseholds = households.length > 0;
        $('[data-action="download-all"]').disabled = !hasHouseholds;
        $('[data-action="send"]').disabled = !hasHouseholds || sentCount === households.length;
        $('#fdPeriodView').hidden = false;
    };

    const loadPeriod = async () => {
        const select = $('#fdPeriod');
        const periodId = select?.value;
        const request = ++loadRequest;
        const current = () => request === loadRequest && select === $('#fdPeriod') && select.value === periodId;
        view = null;
        householdPage = 1;
        receiptPage = 1;
        $('#fdPeriodView').hidden = true;
        $('[data-action="download-all"]').disabled = true;
        $('[data-action="send"]').disabled = true;
        if (!periodId) return;
        try {
            const response = await api(`/api/chung-tu/ky-thu/${periodId}`);
            if (!current() || response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được chứng từ của kỳ thu.'));
                return;
            }
            view = response.data;
            render();
        } catch {
            if (current()) showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    const loadPeriods = async () => {
        const select = $('#fdPeriod');
        const request = ++loadRequest;
        try {
            const response = await api('/api/ky-thu');
            if (request !== loadRequest || select !== $('#fdPeriod') || response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được danh sách kỳ thu.'));
                return;
            }
            periods = response.data ?? [];
            select.replaceChildren(...periods.map((period) => {
                const option = document.createElement('option');
                option.value = period.id;
                option.textContent = `${periodName(period)} · hạn nộp ${formatDate(period.dueDate)}`;
                return option;
            }));
            $('#fdNoPeriod').hidden = periods.length > 0;
            if (periods.length > 0) await loadPeriod(); // kỳ mới nhất được chọn sẵn
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    // ---- Thao tác ----

    const withBusy = async (button, work) => {
        if (busy) return;
        busy = true;
        const previous = button.textContent;
        button.disabled = true;
        button.textContent = 'Đang xử lý...';
        try {
            await work();
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        } finally {
            busy = false;
            button.textContent = previous;
            button.disabled = false;
            if (view) render(); // đặt lại trạng thái bật/tắt của các nút theo dữ liệu
        }
    };

    const sendNotices = async (button) => {
        if (!view) return;
        const unsent = view.households.filter((h) => !h.noticeSentAt).length;
        if (!window.confirm(`Gửi giấy báo ${periodName(view)} lên cổng cư dân cho ${unsent} hộ chưa được gửi?`)) return;

        await withBusy(button, async () => {
            const response = await fetch(`/api/chung-tu/ky-thu/${view.billingPeriodId}/gui-giay-bao`, {
                method: 'POST',
                credentials: 'same-origin',
                headers: { Accept: 'application/json' }
            });
            if (response.status === 401) {
                window.redirectToLogin();
                return;
            }
            let data = null;
            try { data = await response.json(); } catch { /* bỏ qua */ }
            if (!response.ok) {
                showAlert(messageFor({ status: response.status, data }, 'Không gửi được giấy báo.'));
                return;
            }
            showAlert(data.sent > 0
                ? `Đã gửi giấy báo cho ${data.sent} hộ. Cư dân thấy ở mục Thông báo mới và tải PDF ở thẻ Khoản cần đóng.`
                : 'Mọi hộ của kỳ đã được gửi giấy báo trước đó, không gửi lại.', true);
            await loadPeriod();
        });
    };

    const onClick = (event) => {
        if (!inRoot(event.target)) return;
        const pagerButton = event.target.closest?.('[data-fd-page]');
        if (pagerButton) {
            const step = Number(pagerButton.dataset.step);
            if (pagerButton.dataset.fdPage === 'households') householdPage += step;
            else receiptPage += step;
            render();
            return;
        }
        const button = event.target.closest?.('[data-action]');
        if (!button) return;
        const action = button.dataset.action;
        if (action === 'einvoice') {
            // AC-026: chưa có mẫu hóa đơn điện tử nên không tạo chứng từ nào, chỉ giải thích
            showAlert(button.dataset.message);
            return;
        }
        if (!view) return;
        hideAlert();
        const periodId = view.billingPeriodId;
        if (action === 'send') void sendNotices(button);
        else if (action === 'download-all') {
            void withBusy(button, () => downloadPdf(`/api/chung-tu/ky-thu/${periodId}/giay-bao`, 'giay-bao-phi.pdf'));
        } else if (action === 'notice') {
            void withBusy(button, () => downloadPdf(
                `/api/chung-tu/ky-thu/${periodId}/giay-bao/${button.dataset.householdId}`, 'giay-bao-phi.pdf'));
        } else if (action === 'receipt') {
            void withBusy(button, () => downloadPdf(
                `/api/chung-tu/bien-nhan/${button.dataset.paymentId}`, `bien-nhan-${button.dataset.receiptNumber}.pdf`));
        }
    };

    const onChange = (event) => {
        if (inRoot(event.target) && event.target.id === 'fdPeriod') {
            hideAlert();
            void loadPeriod();
        }
    };

    const init = () => {
        const root = document.getElementById(rootId);
        if (!root) return;
        if (root !== mountedRoot) {
            mountedRoot = root;
            periods = [];
            view = null;
            busy = false;
        }
        if (!bound) {
            document.addEventListener('click', onClick);
            document.addEventListener('change', onChange);
            bound = true;
        }
        void loadPeriods();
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
