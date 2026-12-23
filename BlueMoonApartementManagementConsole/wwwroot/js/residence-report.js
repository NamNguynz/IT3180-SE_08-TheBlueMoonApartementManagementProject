// Trang Báo cáo cư trú (PBI-025, gộp PBI-045). Số liệu và mẫu file nằm ở ResidenceReportService / ResidenceReportFiles;
// file này chỉ đọc bộ lọc, hiện báo cáo và tải file Excel/PDF qua API api/bao-cao/cu-tru.
(() => {
    const rootId = 'residenceReport';
    let report = null;        // báo cáo đang hiện (ResidenceReportResponse)
    let shownQuery = '';      // query của báo cáo đang hiện: nút xuất dùng đúng query này để file khớp với màn hình
    let loadRequest = 0;      // lượt tải mới nhất: phản hồi của lượt cũ bị bỏ qua
    let busy = false;
    // Listener gắn trên document để không mất khi Blazor thay DOM; mountedRoot dùng để nhận ra lần mount mới.
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const inRoot = (node) => Boolean(node && document.getElementById(rootId)?.contains(node));
    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);
    const $$ = (selector) => [...document.querySelectorAll(`#${rootId} ${selector}`)];

    // API trả DateOnly dạng "2026-12-21"
    const formatDate = (iso) => {
        if (!iso) return '';
        const [y, m, d] = String(iso).slice(0, 10).split('-');
        return `${d}/${m}/${y}`;
    };
    const formatTime = (value) => new Intl.DateTimeFormat('vi-VN', {
        timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit', year: 'numeric'
    }).format(new Date(value));
    // en-CA cho dạng yyyy-MM-dd đúng như ô input date cần
    const todayIso = () => new Intl.DateTimeFormat('en-CA', {
        timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit'
    }).format(new Date());

    const showAlert = (message, success = false) => {
        const alert = $('#rrAlert');
        if (!alert) return;
        alert.textContent = message;
        alert.classList.toggle('alert-success', success);
        alert.hidden = false;
        alert.scrollIntoView?.({ behavior: 'smooth', block: 'nearest' });
    };
    const hideAlert = () => {
        const alert = $('#rrAlert');
        if (alert) alert.hidden = true;
    };

    const messageFor = (status, data, fallback) => {
        if (status === 403) return 'Bạn không có quyền xem báo cáo cư trú.';
        return data?.message ?? fallback;
    };

    const setExportEnabled = (enabled) => $$('[data-action]').forEach((button) => { button.disabled = !enabled; });

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        if (className) td.className = className;
        return td;
    };

    // ---- Hiện báo cáo ----

    const render = () => {
        $('#rrRange').textContent =
            `Kỳ báo cáo: ${report.rangeLabel} (từ ${formatDate(report.from)} đến ${formatDate(report.to)}). ` +
            `Lập lúc ${formatTime(report.generatedAt)}.`;

        const countRows = report.changeCounts.map((c) => {
            const tr = document.createElement('tr');
            tr.append(cell(c.label), cell(String(c.count), 'num'));
            return tr;
        });
        const total = document.createElement('tr');
        const totalLabel = cell('Tổng cộng');
        const totalCount = cell(String(report.totalChanges), 'num');
        totalLabel.style.fontWeight = totalCount.style.fontWeight = '600';
        total.append(totalLabel, totalCount);
        $('#rrCounts').replaceChildren(...countRows, total);

        // Các dòng hiện trạng do trang sinh sẵn từ ResidenceReportLabels.SnapshotFields, ở đây chỉ điền số
        $$('[data-field]').forEach((td) => { td.textContent = String(report.snapshot[td.dataset.field] ?? 0); });

        $('#rrChanges').replaceChildren(...report.changes.map((c) => {
            const tr = document.createElement('tr');
            tr.append(
                cell(formatDate(c.fromDate)), cell(c.typeLabel), cell(c.fullName), cell(formatDate(c.dateOfBirth)),
                cell(c.gender), cell(c.identityNumber || '—'), cell(c.apartmentCode), cell(c.householdNumber),
                cell(c.place || '—'), cell(c.toDate ? formatDate(c.toDate) : '—'));
            return tr;
        }));
        $('#rrChangesEmpty').hidden = report.changes.length > 0;
        $('#rrContent').hidden = false;
    };

    const currentQuery = () => {
        const form = $('#rrFilter');
        const params = new URLSearchParams();
        params.set('ky', form.elements.ky.value);
        if (form.elements.moc.value) params.set('moc', form.elements.moc.value);
        return params.toString();
    };

    const load = async () => {
        const query = currentQuery();
        const request = ++loadRequest;
        const root = document.getElementById(rootId);
        const current = () => request === loadRequest && root === document.getElementById(rootId);
        report = null;
        setExportEnabled(false);
        $('#rrContent').hidden = true;
        $('#rrLoading').hidden = false;
        try {
            const response = await fetch(`/api/bao-cao/cu-tru?${query}`, {
                credentials: 'same-origin',
                headers: { Accept: 'application/json' }
            });
            if (!current()) return;
            if (response.status === 401) {
                window.redirectToLogin();
                return;
            }
            let data = null;
            try { data = await response.json(); } catch { /* phản hồi không có JSON */ }
            if (!current()) return;
            if (!response.ok) {
                showAlert(messageFor(response.status, data, 'Không lập được báo cáo cư trú.'));
                return;
            }
            report = data;
            shownQuery = query;
            render();
            setExportEnabled(true);
        } catch {
            if (current()) showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        } finally {
            if (current()) $('#rrLoading').hidden = true;
        }
    };

    // ---- Xuất file ----

    // Lấy file qua fetch để báo lỗi rõ ràng (hết phiên, không có quyền...) thay vì mở trang JSON lỗi
    const download = async (button) => {
        if (busy || !report) return;
        busy = true;
        const format = button.dataset.action; // excel | pdf
        const previous = button.textContent;
        setExportEnabled(false);
        button.textContent = 'Đang xuất...';
        try {
            const response = await fetch(`/api/bao-cao/cu-tru/${format}?${shownQuery}`, { credentials: 'same-origin' });
            if (response.status === 401) {
                window.redirectToLogin();
                return;
            }
            if (!response.ok) {
                let data = null;
                try { data = await response.json(); } catch { /* bỏ qua */ }
                showAlert(messageFor(response.status, data, 'Không xuất được báo cáo.'));
                return;
            }
            const blob = await response.blob();
            const objectUrl = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = objectUrl;
            const match = (response.headers.get('content-disposition') ?? '').match(/filename="?([^";]+)"?/i);
            link.download = match?.[1] ?? `bao-cao-cu-tru.${format === 'pdf' ? 'pdf' : 'xlsx'}`;
            document.body.appendChild(link);
            link.click();
            link.remove();
            setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        } finally {
            busy = false;
            button.textContent = previous;
            setExportEnabled(Boolean(report));
        }
    };

    const switchTab = (tabId) => {
        document.querySelectorAll('[data-rr-tab]').forEach((button) => {
            const active = button.dataset.rrTab === tabId;
            button.classList.toggle('is-active', active);
            button.setAttribute('aria-selected', String(active));
        });
        document.querySelectorAll('#rrTabChanges, #rrTabSnapshot').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === tabId);
        });
    };

    const onClick = (event) => {
        if (!inRoot(event.target)) return;
        const tab = event.target.closest?.('[data-rr-tab]');
        if (tab) {
            switchTab(tab.dataset.rrTab);
            return;
        }
        const button = event.target.closest?.('[data-action]');
        if (!button) return;
        hideAlert();
        void download(button);
    };

    const onSubmit = (event) => {
        if (!inRoot(event.target) || event.target.id !== 'rrFilter') return;
        event.preventDefault();
        hideAlert();
        void load();
    };

    const init = () => {
        const root = document.getElementById(rootId);
        if (!root) return;
        if (root !== mountedRoot) {
            mountedRoot = root;
            report = null;
            shownQuery = '';
            busy = false;
        }
        if (!bound) {
            document.addEventListener('click', onClick);
            document.addEventListener('submit', onSubmit);
            bound = true;
        }
        const moc = $('#rrFilter')?.elements.moc;
        if (moc) {
            moc.max = todayIso();
            if (!moc.value) moc.value = moc.max;
        }
        void load();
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
