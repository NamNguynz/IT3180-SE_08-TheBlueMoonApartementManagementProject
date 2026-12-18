// Cổng cư dân: xem hộ của mình, gửi yêu cầu liên kết tài khoản với nhân khẩu.
(() => {
    const el = (id) => document.getElementById(id);
    const root = () => el('rpTabHousehold');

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

    const loadDues = async () => {
        const result = await api('/api/cu-dan/khoan-can-dong');
        if (result.status === 401 || !result.ok) return;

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
            return card;
        }));
    };

    const loadPayments = async () => {
        const result = await api('/api/cu-dan/lich-su-thanh-toan');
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
            return tr;
        }));
    };

    const onSubmit = async (event) => {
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
        if (goto) switchTab(goto.dataset.rpGoto);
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
        syncClaimMode();
        loadHousehold();
        loadClaims();
        loadDues();
        loadPayments();
        loadServices();
    };
    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
