// Cổng cư dân: xem hộ của mình, gửi yêu cầu liên kết tài khoản với nhân khẩu.
(() => {
    const el = (id) => document.getElementById(id);
    // Mỗi khối tự chạy theo phần tử của mình: Hộ của tôi, Khoản nộp, Gửi xe... đã tách thành trang riêng.
    const root = () => document.querySelector('.resident-portal');

    const labelsFrom = (id) => Object.fromEntries(
        [...(el(id)?.options ?? [])].map((o) => [o.value, o.textContent.trim()]));

    const formatDate = (iso) => {
        if (!iso) return '—';
        const date = new Date(iso);
        if (Number.isNaN(date.getTime())) {
            const [y, m, d] = String(iso).slice(0, 10).split('-');
            return `${d}/${m}/${y}`;
        }
        return new Intl.DateTimeFormat('vi-VN', {
            timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric'
        }).format(date);
    };
    const formatDateTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '—';

    const showAlert = (message, ok) => {
        const box = el('rpAlert');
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
            window.redirectToLogin();
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await res.json(); } catch { /* 204 hoặc không phải JSON */ }
        return { ok: res.ok, status: res.status, data };
    };

    const switchTab = (tabId) => {
        document.querySelectorAll('[data-rp-tab]').forEach((button) => {
            const active = button.dataset.rpTab === tabId;
            button.classList.toggle('is-active', active);
            button.setAttribute('aria-selected', String(active));
        });
        document.querySelectorAll('.resident-portal .tab-panel').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === tabId);
        });
    };

    // ---- Hộ của tôi ----

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text ?? '';
        if (className) td.className = className;
        return td;
    };

    const renderHousehold = (household) => {
        el('rpHouseholdEmpty').hidden = true;
        el('rpHouseholdContent').hidden = false;
        el('rpHouseholdTitle').textContent = `Hộ khẩu ${household.householdNumber}`;
        el('rpApartmentBadge').textContent = household.apartmentCode;
        el('rpApartmentInfo').textContent = household.buildingName
            ? `${household.buildingName} · Căn hộ ${household.apartmentCode}`
            : `Căn hộ ${household.apartmentCode}`;

        const relationships = labelsFrom('rpRelationshipLabels');
        const residence = labelsFrom('rpResidenceLabels');
        const body = el('rpMembers');
        body.replaceChildren(...(household.members ?? []).map((member) => {
            const tr = document.createElement('tr');
            const name = document.createElement('td');
            name.textContent = member.fullName;
            if (member.isHead) {
                const badge = document.createElement('span');
                badge.className = 'badge badge-ok';
                badge.textContent = 'Chủ hộ';
                name.append(' ', badge);
            }
            tr.append(
                name,
                cell(relationships[member.relationship] ?? member.relationship),
                cell(member.gender),
                cell(formatDate(member.dateOfBirth)),
                cell(member.maskedIdentityNumber),
                cell(residence[member.residenceStatus] ?? member.residenceStatus));
            return tr;
        }));
    };

    const loadHousehold = async () => {
        if (!el('rpHouseholdContent')) return;
        const result = await api('/api/cu-dan/ho-cua-toi');
        if (result.status === 401) return;
        if (result.status === 404) {
            el('rpHouseholdEmpty').hidden = false;
            el('rpHouseholdContent').hidden = true;
            return;
        }
        if (!result.ok) {
            showAlert(result.data?.message || 'Không tải được thông tin hộ.', false);
            return;
        }
        renderHousehold(result.data);
    };

    // ---- Yêu cầu liên kết ----

    // Chọn "Khai báo nhân khẩu mới" thì hiện thêm ô giới tính/quan hệ; ô ẩn phải tắt disabled
    // để form.reportValidity() không kiểm tra chúng.
    const syncClaimMode = () => {
        const form = el('rpClaimForm');
        if (!form) return;
        const mode = form.elements.namedItem('mode')?.value ?? 'link';
        form.querySelectorAll('[data-rp-new-field]').forEach((label) => {
            const isNew = mode === 'new';
            label.hidden = !isNew;
            label.querySelectorAll('input, select').forEach((field) => {
                field.disabled = !isNew;
                if (field.name === 'gender') field.required = isNew;
            });
        });
    };

    const statusBadge = (status) => {
        const span = document.createElement('span');
        if (status === 'ChapNhan') { span.className = 'badge badge-ok'; span.textContent = 'Đã chấp nhận'; }
        else if (status === 'TuChoi') { span.className = 'badge badge-warn'; span.textContent = 'Bị từ chối'; }
        else { span.className = 'badge badge-muted'; span.textContent = 'Chờ duyệt'; }
        return span;
    };

    const loadClaims = async () => {
        if (!el('rpClaimList')) return;
        const result = await api('/api/cu-dan/yeu-cau');
        if (result.status === 401 || !result.ok) return;

        const claims = result.data ?? [];
        el('rpClaimEmpty').hidden = claims.length > 0;
        const body = el('rpClaimList');
        body.replaceChildren(...claims.map((claim) => {
            const tr = document.createElement('tr');
            const status = document.createElement('td');
            status.append(statusBadge(claim.status));
            tr.append(
                cell(claim.householdNumber),
                cell(claim.proposedFullName),
                status,
                cell(formatDateTime(claim.createdAt)),
                cell(claim.reviewNote || ''));
            return tr;
        }));
    };

    // ---- Khoản cần đóng & lịch sử thanh toán (PBI-017, PBI-018) ----

    const formatMoney = (value) => Number(value).toLocaleString('vi-VN') + ' đ';
    const formatNumber = (value) => Number(value).toLocaleString('vi-VN');
    const basisLabels = {
        DienTich: 'Diện tích', NhanKhau: 'Nhân khẩu', Ho: 'Theo hộ', CoDinh: 'Cố định', PhuongTien: 'Phương tiện', ChiSo: 'Chỉ số'
    };
    // Kỳ phí chung cư và kỳ thu hộ cùng tháng là hai kỳ khác nhau nên tên phải có loại kỳ (G6-14)
    const periodName = (period) =>
        `${period.kind === 'ThuHo' ? 'Thu hộ' : 'Phí chung cư'} ${String(period.month).padStart(2, '0')}/${period.year}`;
    // Đơn giá bình quân của bậc thang và giá riêng của căn khác giá chung nên ghi rõ để số lượng × đơn giá không gây hiểu nhầm
    const rateNote = (line) => ({ BacThang: ' (bình quân các bậc)', GiaRieng: ' (giá riêng của căn)' })[line.rateSource] ?? '';
    const statusBadgeClass = (status) =>
        status === 'DaNopDu' ? 'badge badge-ok'
            : status === 'NopMotPhan' ? 'badge badge-warn' : 'badge badge-muted';

    const buildTable = (headers, rows) => {
        const table = document.createElement('table');
        table.className = 'data-table';
        const thead = document.createElement('thead');
        const headRow = document.createElement('tr');
        headers.forEach((text) => {
            const th = document.createElement('th');
            th.textContent = text;
            headRow.append(th);
        });
        thead.append(headRow);

        const tbody = document.createElement('tbody');
        rows.forEach((values) => {
            const tr = document.createElement('tr');
            values.forEach((value) => {
                const td = document.createElement('td');
                td.textContent = value ?? '';
                tr.append(td);
            });
            tbody.append(tr);
        });

        table.append(thead, tbody);
        return table;
    };

    // ---- Chứng từ: giấy báo phí và biên nhận PDF (PBI-021) ----
    // Danh sách chứng từ được tải lấy một lần mỗi lượt tải trang, thẻ Khoản cần đóng và Lịch sử nộp dùng chung.
    // Người đã chuyển đi chỉ có chứng từ các kỳ cũ; quy tắc ở FeeDocumentService.

    let documentsRequest = null;

    const fetchDocuments = async () => {
        const result = await api('/api/cu-dan/chung-tu');
        const data = result.ok ? result.data : null;
        return {
            noticePeriodIds: new Set(data?.noticePeriodIds ?? []),
            receipts: new Map((data?.receipts ?? []).map((receipt) => [receipt.paymentId, receipt.receiptNumber]))
        };
    };
    const residentDocuments = () => {
        documentsRequest ??= fetchDocuments();
        return documentsRequest;
    };

    const documentButton = (text, url, fileName) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn-link';
        button.textContent = text;
        button.dataset.docUrl = url;
        button.dataset.docFile = fileName;
        return button;
    };

    // Lấy file qua fetch để báo lỗi rõ ràng (hết phiên, không còn quyền xem) thay vì mở trang JSON lỗi
    const downloadDocument = async (button) => {
        button.disabled = true;
        try {
            const response = await fetch(button.dataset.docUrl, { credentials: 'same-origin', headers: { Accept: 'application/pdf' } });
            if (response.status === 401) {
                window.redirectToLogin();
                return;
            }
            if (!response.ok) {
                let data = null;
                try { data = await response.json(); } catch { /* bỏ qua */ }
                showAlert(data?.message || 'Không tải được file PDF.', false);
                return;
            }
            const blob = await response.blob();
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            const match = (response.headers.get('content-disposition') ?? '').match(/filename="?([^";]+)"?/i);
            link.download = match?.[1] ?? button.dataset.docFile;
            document.body.appendChild(link);
            link.click();
            link.remove();
            setTimeout(() => URL.revokeObjectURL(url), 1000);
        } catch {
            showAlert('Không tải được file PDF. Vui lòng thử lại.', false);
        } finally {
            button.disabled = false;
        }
    };

    const loadDues = async () => {
        if (!el('rpDuesList')) return;
        const [result, documents] = await Promise.all([api('/api/cu-dan/khoan-can-dong'), residentDocuments()]);
        if (result.status === 401 || !result.ok) return;
        intents.clear();

        const dues = result.data ?? [];
        const empty = el('rpDuesEmpty');
        if (empty) empty.hidden = dues.length > 0;

        const statusLabels = labelsFrom('rpPaymentStatusLabels');
        const container = el('rpDuesList');
        if (!container) return;

        container.replaceChildren(...dues.map((due) => {
            const card = document.createElement('section');
            card.className = 'card-box';

            const heading = document.createElement('div');
            heading.className = 'ap-section-heading';
            const titleWrap = document.createElement('div');
            const title = document.createElement('h2');
            title.className = 'card-title';
            title.textContent = periodName(due);
            const sub = document.createElement('p');
            sub.className = 'muted small';
            sub.textContent = `Hạn nộp ${formatDate(due.dueDate)} · Lập ngày ${formatDateTime(due.createdAt)}`;
            titleWrap.append(title, sub);

            const badge = document.createElement('span');
            badge.className = statusBadgeClass(due.status);
            badge.textContent = statusLabels[due.status] ?? due.status;
            heading.append(titleWrap, badge);

            const table = buildTable(
                ['Mã khoản', 'Tên khoản thu', 'Cơ sở tính', 'Số lượng', 'Đơn giá', 'Số tiền'],
                (due.lines ?? []).map((line) => [
                    line.code,
                    line.name,
                    basisLabels[line.calculationBasis] ?? line.calculationBasis ?? '',
                    formatNumber(line.quantity),
                    `${formatMoney(line.rate)}${rateNote(line)}`,
                    formatMoney(line.amount)
                ]));

            const footer = document.createElement('p');
            footer.className = 'muted small';
            footer.textContent =
                `Phải nộp ${formatMoney(due.totalDue)} · Đã nộp ${formatMoney(due.totalPaid)} · Còn thiếu ${formatMoney(due.remaining)}`;

            card.append(heading, table, footer);
            if (documents.noticePeriodIds.has(due.billingPeriodId)) {
                const actions = document.createElement('p');
                actions.className = 'small';
                actions.append(documentButton('Tải giấy báo phí (PDF)',
                    `/api/cu-dan/chung-tu/giay-bao/${due.billingPeriodId}`, 'giay-bao-phi.pdf'));
                card.append(actions);
            }
            if (qrEnabled() && Number(due.remaining) > 0) card.append(qrPanel(due));
            return card;
        }));

        if (qrEnabled()) await loadPendingIntents();
        renderHomeDues(dues);
    };

    // ---- Thanh toán QR (PBI-020) ----
    // Kỳ còn thiếu có ô số tiền (được nộp một phần) và nút tạo mã QR. Quét QR mở trang ngân hàng demo. Mã có hạn 15 phút;
    // trang hỏi lại trạng thái vài giây một lần tới khi tiền về khớp (Đã thanh toán), mã hết hạn hoặc bị thay bằng mã mới.
    // Quy tắc nằm ở ResidentPaymentService và TransactionMatcher.

    const POLL_INTERVAL_MS = 4000;
    const intents = new Map();   // billingPeriodId -> mã thanh toán đang hiện
    let qrTimer = null;
    let lastPollAt = 0;
    let polling = false;

    const qrEnabled = () => el('rpTabDues')?.dataset.qrEnabled === 'true';

    const countdownText = (expiresAt) => {
        const ms = new Date(expiresAt).getTime() - Date.now();
        if (ms <= 0) return 'Đã hết hạn';
        const seconds = Math.floor(ms / 1000);
        return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
    };

    const qrPanel = (due) => {
        const panel = document.createElement('div');
        panel.className = 'qr-pay';
        panel.dataset.periodId = String(due.billingPeriodId);

        const title = document.createElement('h3');
        title.textContent = 'Thanh toán bằng QR';

        const form = document.createElement('form');
        form.className = 'filter-bar';
        form.dataset.qrForm = String(due.billingPeriodId);
        const label = document.createElement('label');
        label.textContent = 'Số tiền thanh toán (đ)';
        const input = document.createElement('input');
        input.type = 'number';
        input.name = 'amount';
        input.required = true;
        input.step = '1';
        input.min = String(Math.min(1000, Number(due.remaining)));
        input.max = String(due.remaining);
        input.value = String(due.remaining);
        label.append(input);
        const actions = document.createElement('div');
        actions.className = 'filter-actions';
        const submit = document.createElement('button');
        submit.type = 'submit';
        submit.className = 'btn-approve';
        submit.textContent = 'Tạo mã QR';
        actions.append(submit);
        form.append(label, actions);

        const hint = document.createElement('p');
        hint.className = 'muted small';
        hint.textContent = 'Có thể nộp một phần, tối thiểu 1.000 đ. Mã QR có hiệu lực 15 phút; tạo mã mới thì mã cũ bị hủy.';

        const error = document.createElement('p');
        error.className = 'alert';
        error.setAttribute('role', 'alert');
        error.dataset.qrError = '';
        error.hidden = true;

        const box = document.createElement('div');
        box.className = 'qr-pay-box';
        box.hidden = true;

        panel.append(title, form, hint, error, box);
        return panel;
    };

    const panelOf = (periodId) => document.querySelector(`.qr-pay[data-period-id="${periodId}"]`);

    const renderIntent = (intent) => {
        const panel = panelOf(intent.billingPeriodId);
        if (!panel) return;
        intents.set(intent.billingPeriodId, intent);
        panel.querySelector('[data-qr-error]').hidden = true;

        const pending = intent.status === 'ChoThanhToan';
        const statusLabels = labelsFrom('rpIntentStatusLabels');
        const info = document.createElement('dl');
        info.className = 'qr-pay-info';
        const add = (term, value, className) => {
            const dt = document.createElement('dt');
            dt.textContent = term;
            const dd = document.createElement('dd');
            dd.textContent = value;
            if (className) dd.className = className;
            info.append(dt, dd);
        };
        add('Mã giao dịch', intent.reference, 'qr-pay-reference');
        add('Số tiền', formatMoney(intent.amount));
        add('Nội dung chuyển khoản', intent.transferContent);
        add('Trạng thái', statusLabels[intent.status] ?? intent.status);
        if (pending) add('Hết hạn sau', countdownText(intent.expiresAt), 'qr-pay-countdown');
        if (intent.receiptNumber) add('Biên nhận', intent.receiptNumber);

        const children = [];
        if (pending) {
            const image = document.createElement('img');
            image.className = 'qr-pay-image';
            image.alt = `Mã QR thanh toán ${intent.reference}`;
            image.width = 200;
            image.height = 200;
            image.src = intent.qrImageUrl;
            children.push(image);
        }
        const details = document.createElement('div');
        details.append(info);
        if (pending) {
            const link = document.createElement('a');
            link.className = 'btn-link';
            link.href = intent.demoBankUrl;
            link.target = '_blank';
            link.rel = 'noopener';
            link.textContent = 'Mở trang ngân hàng (nếu không quét được QR)';
            details.append(link);
        }
        if (intent.unmatchedNote) {
            const note = document.createElement('p');
            note.className = 'muted small';
            note.textContent = `Ngân hàng đã báo một giao dịch nhưng chưa ghi nhận được: ${intent.unmatchedNote} Kế toán sẽ kiểm tra.`;
            details.append(note);
        }
        children.push(details);

        const box = panel.querySelector('.qr-pay-box');
        box.dataset.expiresAt = intent.expiresAt;
        box.replaceChildren(...children);
        box.hidden = false;
        panel.querySelector('button[type="submit"]').textContent = pending ? 'Tạo mã mới' : 'Tạo mã QR';
        if (pending) startQrTimer();
    };

    const loadPendingIntents = async () => {
        if (!el('rpDuesList')) return;
        const result = await api('/api/cu-dan/thanh-toan/dang-cho');
        if (!result.ok) return;
        (result.data ?? []).forEach(renderIntent);
    };

    const createIntent = async (form) => {
        if (!form.reportValidity()) return;
        const panel = form.closest('.qr-pay');
        const button = form.querySelector('button[type="submit"]');
        button.disabled = true;
        try {
            const result = await api('/api/cu-dan/thanh-toan', {
                method: 'POST',
                body: { billingPeriodId: Number(form.dataset.qrForm), amount: Number(form.elements.namedItem('amount').value) }
            });
            if (result.status === 401) return;
            if (!result.ok) {
                const error = panel.querySelector('[data-qr-error]');
                error.textContent = result.data?.message || 'Không tạo được mã thanh toán.';
                error.hidden = false;
                return;
            }
            renderIntent(result.data);
        } finally {
            button.disabled = false;
        }
    };

    const stopQrTimer = () => {
        if (qrTimer) clearInterval(qrTimer);
        qrTimer = null;
    };

    // Mỗi giây: cập nhật đồng hồ đếm ngược; vài giây một lần: hỏi lại trạng thái các mã đang chờ
    const tick = async () => {
        if (!el('rpDuesList')) {
            stopQrTimer();
            return;
        }
        const pending = [...intents.values()].filter((intent) => intent.status === 'ChoThanhToan');
        if (pending.length === 0) {
            stopQrTimer();
            return;
        }
        document.querySelectorAll('.qr-pay-box').forEach((box) => {
            const countdown = box.querySelector('.qr-pay-countdown');
            if (countdown) countdown.textContent = countdownText(box.dataset.expiresAt);
        });
        if (polling || Date.now() - lastPollAt < POLL_INTERVAL_MS) return;

        polling = true;
        lastPollAt = Date.now();
        try {
            for (const intent of pending) {
                const result = await api(`/api/cu-dan/thanh-toan/${intent.id}`);
                if (!result.ok) continue;
                const updated = result.data;
                if (updated.status === intent.status && updated.unmatchedNote === intent.unmatchedNote) continue;
                renderIntent(updated);
                if (updated.status === 'DaThanhToan') {
                    showAlert(`Đã nhận thanh toán ${formatMoney(updated.amount)} theo mã ${updated.reference}. ` +
                        `Biên nhận ${updated.receiptNumber}.`, true);
                    documentsRequest = null; // lần nộp mới có biên nhận mới
                    await Promise.all([loadDues(), loadPayments()]);
                }
            }
        } finally {
            polling = false;
        }
    };

    const startQrTimer = () => {
        if (!qrTimer) qrTimer = setInterval(() => void tick(), 1000);
    };

    const loadPayments = async () => {
        if (!el('rpPaymentList')) return;
        const [result, documents] = await Promise.all([api('/api/cu-dan/lich-su-thanh-toan'), residentDocuments()]);
        if (result.status === 401 || !result.ok) return;

        const payments = result.data ?? [];
        const empty = el('rpPaymentEmpty');
        if (empty) empty.hidden = payments.length > 0;

        const methodLabels = labelsFrom('rpPaymentMethodLabels');
        const body = el('rpPaymentList');
        if (!body) return;

        body.replaceChildren(...payments.map((payment) => {
            const tr = document.createElement('tr');
            [
                periodName(payment),
                formatMoney(payment.amount),
                formatDate(payment.paidAt),
                formatDateTime(payment.recordedAt),
                methodLabels[payment.method] ?? payment.method,
                payment.reference || payment.note || ''
            ].forEach((value) => {
                const td = document.createElement('td');
                td.textContent = value;
                tr.append(td);
            });
            const receipt = document.createElement('td');
            const receiptNumber = documents.receipts.get(payment.id);
            if (receiptNumber) {
                receipt.append(documentButton(`${receiptNumber} (PDF)`,
                    `/api/cu-dan/chung-tu/bien-nhan/${payment.id}`, `bien-nhan-${receiptNumber}.pdf`));
            } else {
                receipt.textContent = '—';
            }
            tr.append(receipt);
            return tr;
        }));
        renderHomePayments(payments);
    };

    // ---- Trang chủ: lời chào, căn hộ của tôi, công nợ, phản ánh, thanh toán gần đây ----
    // Các khối này chỉ có ở tab Tổng quan; tab khác vẫn dùng dữ liệu tải chung ở trên nên không gọi API hai lần.

    const ownershipLabels = () => labelsFrom('rpOwnershipRoleLabels');

    const renderHomeApartments = (apartments) => {
        const list = el('rpHomeApartmentList');
        if (!list) return;
        const roles = ownershipLabels();
        list.replaceChildren(...apartments.map((apartment) => {
            const item = document.createElement('article');
            item.className = 'rp-home-item';
            const head = document.createElement('div');
            head.className = 'rp-home-item-head';
            const code = document.createElement('strong');
            code.textContent = apartment.code;
            head.append(code);
            if (apartment.isResiding) {
                const badge = document.createElement('span');
                badge.className = 'badge badge-ok';
                badge.textContent = 'Đang ở';
                head.append(badge);
            }
            if (apartment.ownershipRole) {
                const badge = document.createElement('span');
                badge.className = apartment.ownershipRole === 'ChuSoHuu' ? 'badge badge-ok' : 'badge badge-muted';
                badge.textContent = roles[apartment.ownershipRole] ?? apartment.ownershipRole;
                head.append(badge);
            }
            const meta = document.createElement('span');
            meta.className = 'muted small';
            meta.textContent = [
                apartment.buildingName,
                `Tầng ${apartment.floor}`,
                `${formatNumber(apartment.area)} m²`
            ].filter(Boolean).join(' · ');
            item.append(head, meta);
            return item;
        }));
        el('rpHomeApartmentEmpty').hidden = apartments.length > 0;
        el('rpHomeApartmentCount').textContent = apartments.length ? `${apartments.length} căn hộ` : 'Chưa có';
    };

    const renderHome = (home) => {
        el('rpHomeGreeting').textContent = `Xin chào, ${home.fullName}`;
        const living = (home.apartments ?? []).find((apartment) => apartment.isResiding);
        el('rpHomeSubtitle').textContent = living
            ? `Bạn đang ở căn hộ ${living.code}${living.buildingName ? ` · ${living.buildingName}` : ''}.`
            : 'Tài khoản chưa có căn hộ đang ở; dưới đây là các căn hộ bạn có quyền sở hữu hoặc thuê.';
        renderHomeApartments(home.apartments ?? []);
    };

    const loadHome = async () => {
        if (!el('rpHomeGreeting')) return;
        const [result, duesResult] = await Promise.all([
            api('/api/cu-dan/trang-chu'),
            api('/api/cu-dan/khoan-can-dong')
        ]);
        if (result.status === 401) return;
        // Công nợ của khối Tổng quan: không còn tab riêng nên tải ngay ở đây
        if (duesResult.ok) renderHomeDues(duesResult.data ?? []);
        else {
            const badge = el('rpHomeDebtBadge');
            if (badge) { badge.textContent = 'Chưa có dữ liệu'; badge.className = 'badge badge-muted'; }
            el('rpHomeDebtSummary')?.replaceChildren();
            el('rpHomeCurrentPeriod')?.replaceChildren();
        }
        if (result.status === 404) {
            el('rpHomeGreeting').textContent = 'Xin chào';
            el('rpHomeSubtitle').textContent =
                'Tài khoản chưa được liên kết với nhân khẩu nào. Hãy gửi yêu cầu liên kết để Ban quản trị duyệt.';
            renderHomeApartments([]);
            return;
        }
        if (!result.ok) {
            el('rpHomeSubtitle').textContent = result.data?.message || 'Không tải được thông tin trang chủ.';
            return;
        }
        renderHome(result.data);
    };

    const renderHomeDues = (dues) => {
        const stats = el('rpHomeDebtSummary');
        if (!stats) return;

        const totalRemaining = dues.reduce((sum, due) => sum + Number(due.remaining), 0);
        const unpaidPeriods = dues.filter((due) => Number(due.remaining) > 0).length;
        const badge = el('rpHomeDebtBadge');
        badge.textContent = totalRemaining > 0 ? 'Còn khoản chưa đóng' : 'Đã đóng đủ';
        badge.className = totalRemaining > 0 ? 'badge badge-warn' : 'badge badge-ok';

        stats.replaceChildren(...[
            ['Tổng còn thiếu', formatMoney(totalRemaining)],
            ['Kỳ chưa đóng đủ', `${unpaidPeriods} kỳ`],
            ['Số kỳ phát sinh', `${dues.length} kỳ`]
        ].map(([label, value]) => {
            const item = document.createElement('div');
            item.className = 'rp-home-stat';
            const term = document.createElement('span');
            term.textContent = label;
            const amount = document.createElement('strong');
            amount.textContent = value;
            item.append(term, amount);
            return item;
        }));

        const container = el('rpHomeCurrentPeriod');
        const current = [...dues].sort((a, b) =>
            (b.year - a.year) || (b.month - a.month) || (b.billingPeriodId - a.billingPeriodId))[0];
        if (!current) {
            container.replaceChildren();
            return;
        }
        const box = document.createElement('div');
        box.className = 'rp-home-period';
        const title = document.createElement('strong');
        title.textContent = `Kỳ phí hiện tại: ${periodName(current)}`;
        const meta = document.createElement('span');
        meta.className = 'muted small';
        meta.textContent =
            `Hạn nộp ${formatDate(current.dueDate)} · Phải nộp ${formatMoney(current.totalDue)} · ` +
            `Đã nộp ${formatMoney(current.totalPaid)} · Còn thiếu ${formatMoney(current.remaining)}`;
        box.append(title, meta);
        container.replaceChildren(box);
    };

    const renderHomePayments = (payments) => {
        const body = el('rpHomePaymentRows');
        if (!body) return;
        const methods = labelsFrom('rpPaymentMethodLabels');
        const recent = payments.slice(0, 5);
        body.replaceChildren(...recent.map((payment) => {
            const tr = document.createElement('tr');
            [
                periodName(payment),
                formatMoney(payment.amount),
                formatDate(payment.paidAt),
                methods[payment.method] ?? payment.method
            ].forEach((value) => tr.append(cell(value)));
            return tr;
        }));
        el('rpHomePaymentEmpty').hidden = recent.length > 0;
    };

    const loadHomeComplaints = async () => {
        if (!el('rpHomeComplaints')) return;
        const result = await api('/api/cong-dong/phan-anh');
        if (result.status === 401 || !result.ok) return;

        const statusLabels = {
            Received: 'Đã tiếp nhận', InProgress: 'Đang xử lý', Resolved: 'Đã giải quyết', Rejected: 'Từ chối'
        };
        const complaints = result.data ?? [];
        el('rpHomeComplaints').replaceChildren(...complaints.slice(0, 5).map((complaint) => {
            const item = document.createElement('article');
            item.className = 'rp-home-item';
            const head = document.createElement('div');
            head.className = 'rp-home-item-head';
            const code = document.createElement('strong');
            code.textContent = complaint.code;
            const type = document.createElement('span');
            type.className = 'badge badge-muted';
            type.textContent = complaint.type;
            const status = document.createElement('span');
            status.className = complaint.status === 'Resolved' ? 'badge badge-ok'
                : complaint.status === 'Rejected' ? 'badge badge-warn' : 'badge badge-muted';
            status.textContent = statusLabels[complaint.status] ?? complaint.status;
            head.append(code, type, status);
            const content = document.createElement('span');
            content.className = 'muted small';
            content.textContent = complaint.content;
            const meta = document.createElement('span');
            meta.className = 'muted small';
            meta.textContent = `Gửi ${formatDateTime(complaint.createdAt)}` +
                (complaint.reply ? ` · Phản hồi: ${complaint.reply}` : '');
            item.append(head, content, meta);
            return item;
        }));
        el('rpHomeComplaintsEmpty').hidden = complaints.length > 0;
    };

    // ---- Gửi xe: tự chọn chỗ trống (PBI-039) ----
    // Hạn mức do máy chủ quyết định (ParkingOptions, mặc định 3 chỗ/người); giao diện chỉ khóa ô khi đã đủ.

    let parkingState = null;
    let selectedSlot = null;

    const loadParking = async () => {
        if (!el('rpTabParking')) return;
        const result = await api('/api/cu-dan/gui-xe');
        if (result.status === 401) return;
        if (!result.ok) {
            el('rpParkingSummary').textContent = result.data?.message || 'Không tải được dữ liệu gửi xe.';
            return;
        }
        parkingState = result.data;
        selectedSlot = null;
        renderParking();
    };

    const renderParking = () => {
        if (!parkingState) return;
        const { maxSlots, usedSlots, vehicles, slots, vehicleTypes } = parkingState;
        el('rpParkingSummary').textContent = `Bạn đang dùng ${usedSlots}/${maxSlots} chỗ gửi xe.`;
        const full = usedSlots >= maxSlots;
        el('rpParkingLimitBadge').textContent = full ? 'Đã đủ chỗ' : `Còn ${maxSlots - usedSlots} chỗ`;
        el('rpParkingLimitBadge').className = full ? 'badge badge-warn' : 'badge badge-ok';

        const typeSelect = el('rpParkingTypeSelect');
        const currentType = typeSelect.value;
        typeSelect.replaceChildren(new Option('Chọn loại xe', ''),
            ...vehicleTypes.map((type) => new Option(type.name, String(type.id))));
        if ([...typeSelect.children].some((option) => option.value === currentType))
            typeSelect.value = currentType;

        const zones = new Map();
        slots.forEach((slot) => {
            if (!zones.has(slot.zoneCode)) zones.set(slot.zoneCode, { name: slot.zoneName, slots: [] });
            zones.get(slot.zoneCode).slots.push(slot);
        });
        el('rpParkingGrid').replaceChildren(...[...zones.entries()].map(([zoneCode, zone]) => {
            const wrap = document.createElement('div');
            wrap.className = 'rp-slot-zone';
            const heading = document.createElement('h3');
            heading.textContent = `${zoneCode} – ${zone.name}`;
            const cells = document.createElement('div');
            cells.className = 'rp-slot-grid';
            cells.style.setProperty('--cols', String(Math.max(...zone.slots.map((slot) => slot.col), 1)));
            cells.append(...zone.slots.map((slot) => {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'rp-slot';
                button.textContent = `${slot.row}-${String(slot.col).padStart(2, '0')}`;
                button.title = slot.available ? `${slot.code} – còn trống`
                    : `${slot.code} – đã có xe hoặc không dùng được`;
                button.disabled = !slot.available || full;
                button.dataset.slotId = String(slot.id);
                button.classList.toggle('is-free', slot.available);
                button.classList.toggle('is-selected', selectedSlot?.id === slot.id);
                return button;
            }));
            wrap.append(heading, cells);
            return wrap;
        }));

        const body = el('rpMyVehicleRows');
        body.replaceChildren(...vehicles.map((vehicle) => {
            const tr = document.createElement('tr');
            [vehicle.vehicleTypeName, vehicle.plate ?? 'Không biển',
                vehicle.slotCode ?? 'Chưa có chỗ', formatDate(vehicle.createdAt)]
                .forEach((value) => tr.append(cell(value)));
            const actions = document.createElement('td');
            const cancel = document.createElement('button');
            cancel.type = 'button';
            cancel.className = 'btn-link';
            cancel.dataset.cancelVehicle = String(vehicle.id);
            cancel.textContent = 'Hủy gửi';
            actions.append(cancel);
            tr.append(actions);
            return tr;
        }));
        el('rpMyVehicleEmpty').hidden = vehicles.length > 0;

        el('rpParkingSelectedSlot').value = selectedSlot?.code ?? '';
        el('rpParkingSubmit').disabled = !selectedSlot || full;
    };

    const selectParkingSlot = (slotId) => {
        const slot = parkingState?.slots.find((item) => item.id === slotId);
        if (!slot?.available) return;
        selectedSlot = slot;
        renderParking();
    };

    const registerParking = async (form) => {
        if (!selectedSlot) {
            showAlert('Hãy chọn một chỗ trống trên lưới.', false);
            return;
        }
        if (!form.reportValidity()) return;
        const button = el('rpParkingSubmit');
        button.disabled = true;
        try {
            const result = await api('/api/cu-dan/gui-xe', {
                method: 'POST',
                body: {
                    vehicleTypeId: Number(form.elements.namedItem('vehicleTypeId').value) || null,
                    plate: form.elements.namedItem('plate').value.trim() || null,
                    slotId: selectedSlot.id
                }
            });
            if (result.status === 401) return;
            if (!result.ok) {
                showAlert(result.data?.message || 'Không đăng ký được gửi xe.', false);
                return;
            }
            form.reset();
            showAlert(`Đã đăng ký gửi xe tại chỗ ${result.data.slotCode}.`, true);
            await loadParking();
        } finally {
            button.disabled = false;
        }
    };

    const cancelVehicleRegistration = async (vehicleId) => {
        if (!window.confirm('Hủy gửi xe này và nhả chỗ đỗ?')) return;
        const result = await api(`/api/cu-dan/gui-xe/${vehicleId}`, { method: 'DELETE' });
        if (result.status === 401) return;
        if (!result.ok) {
            showAlert(result.data?.message || 'Không hủy được gửi xe.', false);
            return;
        }
        showAlert('Đã hủy gửi xe và nhả chỗ đỗ.', true);
        await loadParking();
    };

    const onSubmit = async (event) => {
        if (event.target.id === 'rpParkingForm') {
            event.preventDefault();
            await registerParking(event.target);
            return;
        }
        if (event.target.dataset?.qrForm && event.target.closest('#rpTabDues')) {
            event.preventDefault();
            await createIntent(event.target);
            return;
        }
        if (event.target.id !== 'rpClaimForm') return;
        event.preventDefault();

        const form = event.target;
        if (!form.reportValidity()) return;

        const mode = form.elements.namedItem('mode').value;
        const body = {
            householdNumber: form.elements.namedItem('householdNumber').value.trim(),
            fullName: form.elements.namedItem('fullName').value.trim(),
            dateOfBirth: form.elements.namedItem('dateOfBirth').value,
            note: form.elements.namedItem('note').value.trim() || null
        };
        if (mode === 'new') {
            body.gender = form.elements.namedItem('gender').value;
            body.relationship = form.elements.namedItem('relationship').value;
        }
        const endpoint = mode === 'new'
            ? '/api/cu-dan/yeu-cau-ho-so-moi'
            : '/api/cu-dan/yeu-cau-lien-ket';

        const button = form.querySelector('button[type="submit"]');
        button.disabled = true;
        try {
            const result = await api(endpoint, { method: 'POST', body });
            if (result.status === 401) return;
            if (!result.ok) {
                showAlert(result.data?.message || 'Không gửi được yêu cầu.', false);
                return;
            }
            form.reset();
            syncClaimMode();
            showAlert('Đã gửi yêu cầu. Ban quản trị sẽ xem xét và xác nhận.', true);
            await loadClaims();
        } finally {
            button.disabled = false;
        }
    };

    document.addEventListener('click', (event) => {
        const tab = event.target.closest?.('[data-rp-tab]');
        if (tab) {
            switchTab(tab.dataset.rpTab);
            return;
        }
        const goto = event.target.closest?.('[data-rp-goto]');
        if (goto) {
            switchTab(goto.dataset.rpGoto);
            return;
        }
        const slot = event.target.closest?.('[data-slot-id]');
        if (slot && el('rpTabParking')?.contains(slot)) {
            selectParkingSlot(Number(slot.dataset.slotId));
            return;
        }
        const cancelVehicle = event.target.closest?.('[data-cancel-vehicle]');
        if (cancelVehicle && el('rpTabParking')?.contains(cancelVehicle)) {
            void cancelVehicleRegistration(Number(cancelVehicle.dataset.cancelVehicle));
            return;
        }
        const documentLink = event.target.closest?.('[data-doc-url]');
        if (documentLink && root()) void downloadDocument(documentLink);
    });
    document.addEventListener('submit', onSubmit);
    document.addEventListener('change', (event) => {
        if (event.target.id === 'rpClaimMode') syncClaimMode();
    });

    // ---- Dịch vụ của hộ (G6-5) ----

    const serviceLabels = { Dien: 'Điện', Nuoc: 'Nước', Internet: 'Internet' };
    const monthLabel = (year, month) => `${String(month).padStart(2, '0')}/${year}`;

    const fillRows = (bodyId, emptyId, rows) => {
        const body = el(bodyId);
        if (!body) return;
        body.replaceChildren(...rows.map((values) => {
            const tr = document.createElement('tr');
            values.forEach((value) => tr.append(cell(value)));
            return tr;
        }));
        const empty = el(emptyId);
        if (empty) empty.hidden = rows.length > 0;
    };

    // Không có tab (cờ ServicesV2 tắt) thì không gọi API. Trang đã đổi trong lúc chờ thì bỏ kết quả.
    const loadServices = async () => {
        if (!el('rpTabServices')) return;
        const result = await api('/api/cu-dan/dich-vu');
        if (result.status === 401 || !el('rpTabServices')) return;

        const error = el('rpServicesError');
        const content = el('rpServicesContent');
        if (!result.ok) {
            error.textContent = result.data?.message || 'Không tải được dịch vụ của hộ.';
            error.hidden = false;
            content.hidden = true;
            return;
        }
        error.hidden = true;
        content.hidden = false;

        const services = result.data ?? {};
        fillRows('rpVehicleList', 'rpVehicleEmpty', (services.vehicles ?? []).map((vehicle) => [
            vehicle.vehicleType,
            vehicle.plate ?? 'Không có biển',
            vehicle.slotCode ?? 'Chưa gán chỗ',
            formatDate(vehicle.registeredAt)
        ]));
        fillRows('rpParkingFeeList', 'rpParkingFeeEmpty', (services.parkingFees ?? []).map((fee) => [
            periodName(fee),
            `${fee.code} – ${fee.name}`,
            formatNumber(fee.quantity),
            formatMoney(fee.rate),
            formatMoney(fee.amount)
        ]));
        fillRows('rpUsageList', 'rpUsageEmpty', (services.usages ?? []).map((usage) => {
            const billed = usage.billingPeriodId != null;
            return [
                monthLabel(usage.year, usage.month),
                serviceLabels[usage.serviceType] ?? usage.serviceType,
                usage.providerName,
                formatNumber(usage.previousReading),
                formatNumber(usage.currentReading),
                `${formatNumber(usage.consumption)} ${usage.unit}`,
                billed ? periodName({ kind: 'ThuHo', month: usage.periodMonth, year: usage.periodYear }) : 'Chưa vào kỳ',
                billed ? `${formatMoney(usage.rate)}${rateNote(usage)}` : '—',
                billed ? formatMoney(usage.amount) : '—'
            ];
        }));
    };

    const load = () => {
        if (!root()) return;
        documentsRequest = null;
        syncClaimMode();
        loadHome();
        loadHousehold();
        loadClaims();
        loadDues();
        loadPayments();
        loadServices();
        loadParking();
        loadHomeComplaints();
    };
    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
