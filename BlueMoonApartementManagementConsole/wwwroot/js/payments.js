// Trang Ghi nhận thu tiền (PBI-016). Quy tắc ghi nhận nằm ở PaymentService;
// file này chỉ hiện tình hình thu theo kỳ, hộp thoại ghi nhận (có bước xác nhận) và gọi API api/thu-tien.
(() => {
    const rootId = 'payments';
    let periods = [];
    let collection = null;   // tình hình thu của kỳ đang chọn
    let collectionRequest = 0;
    let billRequest = 0;
    let bill = null;          // khoản phải thu của hộ đang mở hộp thoại
    let pendingBody = null;   // nội dung đã nhập, chờ Kế toán xác nhận
    let pendingProof = null;  // ảnh minh chứng đã chọn, chờ Kế toán xác nhận
    let page = 1;
    let pageSize = 10;
    // Listener gắn trên document để không mất khi Blazor thay DOM; mountedRoot dùng để nhận ra lần mount mới.
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const inRoot = (node) => Boolean(node && document.getElementById(rootId)?.contains(node));

    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);
    const formValue = (form, name) => form.elements.namedItem(name).value;

    const pad = (n) => String(n).padStart(2, '0');
    const formatMoney = (value) => Number(value).toLocaleString('vi-VN');
    // Thời điểm (lưu UTC): hiển thị theo giờ máy người dùng
    const formatTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '';
    const formatDate = (value) => {
        if (!value) return '';
        const [year, month, day] = value.slice(0, 10).split('-');
        return `${day}/${month}/${year}`;
    };
    // Giá trị cho ô datetime-local theo giờ máy: yyyy-MM-ddTHH:mm
    const localDateTime = (date) =>
        `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
    // Kỳ phí chung cư và kỳ thu hộ cùng tháng là hai kỳ khác nhau nên tên phải có loại kỳ (G6-14)
    const periodName = (period) => `${period.kind === 'ThuHo' ? 'Thu hộ' : 'Phí chung cư'} ${pad(period.month)}/${period.year}`;

    // Nhãn lấy từ datalist (trang sinh ra từ PaymentLabels.cs)
    const labels = (selector) => Object.fromEntries([...$(selector).options].map((o) => [o.value, o.textContent.trim()]));
    const methodLabel = (method) => labels('#pmMethodLabels')[method] ?? method;
    const statusLabel = (status) => labels('#pmStatusLabels')[status] ?? status;
    const statusBadgeClass = (status) => ({
        ChuaNop: 'badge badge-muted',
        NopMotPhan: 'badge badge-warn',
        DaNopDu: 'badge badge-ok'
    })[status] ?? 'badge';

    const showAlert = (message, success = false, selector = '#pmAlert') => {
        const alert = $(selector);
        alert.textContent = message;
        alert.classList.toggle('alert-success', success);
        alert.hidden = false;
        alert.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    };

    const api = async (url, options = {}) => {
        // FormData phải được gửi nguyên vẹn để trình duyệt tự đặt boundary cho multipart
        const isFormData = options.body instanceof FormData;
        const response = await fetch(url, {
            method: options.method ?? 'GET',
            credentials: 'same-origin',
            headers: {
                Accept: 'application/json',
                ...(options.body && !isFormData ? { 'Content-Type': 'application/json' } : {})
            },
            body: options.body ? (isFormData ? options.body : JSON.stringify(options.body)) : undefined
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
        const data = response.data;
        const validationErrors = data?.errors ? Object.values(data.errors).flat().join(' ') : null;
        const message = data?.message ?? validationErrors ?? data?.title;
        if (message) return message;
        if (response.status === 403) return 'Tài khoản hiện tại không có quyền tài chính để thực hiện thao tác.';
        if (response.status >= 500) return `Máy chủ gặp lỗi khi xử lý yêu cầu (${response.status}).`;
        return `${fallback} (HTTP ${response.status}).`;
    };

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text;
        if (className) td.className = className;
        return td;
    };

    // ---- Kỳ thu và tình hình thu ----

    const isSelectedPeriod = (id) => $('#pmPeriod')?.value === String(id);

    const loadPeriods = async () => {
        const select = $('#pmPeriod');
        const request = ++collectionRequest;
        const current = () => request === collectionRequest && select === $('#pmPeriod');
        try {
            const response = await api('/api/ky-thu');
            if (!current() || response.status === 401) return;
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
            $('#pmNoPeriod').hidden = periods.length > 0;
            $('#pmPeriodView').hidden = periods.length === 0;
            if (periods.length > 0) await loadCollection(); // kỳ mới nhất được chọn sẵn
        } catch {
            if (current()) showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    // Tải lỗi thì ẩn bảng, để không còn hiện số liệu của kỳ cũ dưới ô đã chọn kỳ khác (dễ ghi nhầm kỳ)
    const loadCollection = async () => {
        const select = $('#pmPeriod');
        const periodId = select.value;
        // So cả lượt tải để phân biệt hai lần chọn cùng một kỳ theo thứ tự A → B → A.
        const request = ++collectionRequest;
        const current = () => request === collectionRequest && select === $('#pmPeriod') && select.value === periodId;
        collection = null;
        $('#pmPeriodView').hidden = true;
        if (!periodId) return;
        try {
            const response = await api(`/api/thu-tien/ky-thu/${periodId}`);
            if (!current() || response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được tình hình thu của kỳ.'));
                return;
            }
            if (!isSelectedPeriod(response.data?.billingPeriodId)) {
                showAlert('Dữ liệu không khớp kỳ thu đang chọn. Vui lòng tải lại.');
                return;
            }
            collection = response.data;
            $('#pmAlert').hidden = true;
            $('#pmPeriodView').hidden = false;
            renderCollection();
        } catch {
            if (!current()) return;
            $('#pmPeriodView').hidden = true;
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    const renderCollection = () => {
        $('#pmDue').textContent = `${formatMoney(collection.amountDue)} đ`;
        $('#pmPaid').textContent = `${formatMoney(collection.amountPaid)} đ`;
        $('#pmRemaining').textContent = `${formatMoney(collection.remaining)} đ`;

        const status = $('#pmStatus').value;
        const query = $('#pmSearch').value.trim().toLocaleLowerCase('vi');
        const households = collection.households.filter((household) =>
            (!status || household.status === status) &&
            (!query ||
                household.apartmentCode.toLocaleLowerCase('vi').includes(query) ||
                household.building.toLocaleLowerCase('vi').includes(query) ||
                household.householdNumber.toLocaleLowerCase('vi').includes(query)));

        const total = households.length;
        const totalPages = Math.max(1, Math.ceil(total / pageSize));
        if (page > totalPages) page = totalPages;
        const start = (page - 1) * pageSize;
        const shown = households.slice(start, start + pageSize);

        $('#pmHouseholds').replaceChildren(...shown.map((household) => {
            const row = document.createElement('tr');
            const badge = document.createElement('span');
            badge.className = statusBadgeClass(household.status);
            badge.textContent = statusLabel(household.status);
            const statusCell = document.createElement('td');
            statusCell.append(badge);

            const actions = document.createElement('td');
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn-link';
            button.dataset.action = 'open';
            button.dataset.household = household.householdId;
            button.textContent = household.status === 'DaNopDu' ? 'Xem biên nhận' : 'Ghi nhận thu';
            actions.append(button);

            row.append(
                cell(household.apartmentCode),
                cell(household.building),
                cell(household.householdNumber),
                cell(formatMoney(household.amountDue), 'num'),
                cell(formatMoney(household.amountPaid), 'num'),
                cell(formatMoney(household.remaining), 'num'),
                statusCell,
                actions);
            return row;
        }));
        $('#pmHouseholdsEmpty').hidden = total > 0;

        $('#pmPager').hidden = total === 0;
        $('#pmPageInfo').textContent = `Trang ${page} / ${totalPages} (${total} bản ghi)`;
        const prev = $('#pmPrev');
        prev.disabled = page <= 1;
        prev.dataset.page = String(page - 1);
        const next = $('#pmNext');
        next.disabled = page >= totalPages;
        next.dataset.page = String(page + 1);
    };

    // ---- Hộp thoại ghi nhận ----

    const openBill = async (householdId) => {
        const source = collection;
        if (!source || !isSelectedPeriod(source.billingPeriodId)) return;
        const request = ++billRequest;
        const current = () => request === billRequest && source === collection && isSelectedPeriod(source.billingPeriodId);
        try {
            const response = await api(`/api/thu-tien/ky-thu/${source.billingPeriodId}/ho/${householdId}`);
            if (!current() || response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được khoản phải thu của hộ.'));
                return;
            }
            if (response.data.billingPeriodId !== source.billingPeriodId || response.data.householdId !== householdId) {
                showAlert('Khoản phải thu không khớp kỳ hoặc hộ đang chọn. Vui lòng tải lại.');
                return;
            }
            $('#pmReceipt').hidden = true;
            $('#pmDialogAlert').hidden = true;
            showBill(response.data);
            resetForm();
            $('#pmDialog').hidden = false;
            (bill.remaining > 0 ? $('#pmForm').elements.namedItem('amount') : $('.pm-dialog-close')).focus();
        } catch {
            if (current()) showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    const showBill = (data) => {
        bill = data;
        $('#pmDialogPeriod').textContent = `${periodName(bill)} · hạn nộp ${formatDate(bill.dueDate)}`;
        $('#pmDialogTitle').textContent = `Hộ ${bill.householdNumber} · Căn ${bill.apartmentCode} (${bill.building})`;

        $('#pmLines').replaceChildren(...bill.lines.map((line) => {
            const row = document.createElement('tr');
            row.append(cell(`${line.code} – ${line.name}`), cell(formatMoney(line.amount), 'num'));
            return row;
        }));
        $('#pmBillDue').textContent = `${formatMoney(bill.amountDue)} đ`;
        $('#pmBillPaid').textContent = `${formatMoney(bill.amountPaid)} đ`;
        $('#pmBillRemaining').textContent = `${formatMoney(bill.remaining)} đ`;

        $('#pmPayments').replaceChildren(...bill.payments.map((payment) => {
            const row = document.createElement('tr');
            const proofCell = document.createElement('td');
            if (payment.proofImageUrl) {
                const proofLink = document.createElement('a');
                proofLink.href = payment.proofImageUrl;
                proofLink.target = '_blank';
                proofLink.rel = 'noopener noreferrer';
                proofLink.className = 'pm-proof-link';
                proofLink.textContent = 'Xem ảnh';
                proofCell.append(proofLink);
            } else {
                proofCell.textContent = 'Không có ảnh';
            }
            row.append(
                cell(payment.receiptNumber),
                cell(formatTime(payment.paidAt)),
                cell(formatMoney(payment.amount), 'num'),
                cell(methodLabel(payment.method)),
                cell(payment.reference ?? ''),
                cell(payment.payerName ?? ''),
                proofCell,
                cell(`${payment.recordedBy} · ${formatTime(payment.recordedAt)}`));
            return row;
        }));
        $('#pmPaymentsEmpty').hidden = bill.payments.length > 0;

        // Đã nộp đủ thì không còn form ghi nhận
        $('#pmForm').hidden = bill.remaining <= 0;
        $('#pmPaidInFull').hidden = bill.remaining > 0;
    };

    // Chuyển khoản thì bắt buộc mã giao dịch / nội dung để đối chiếu (server cũng kiểm)
    const toggleReference = (form) => {
        const isTransfer = formValue(form, 'method') === 'ChuyenKhoan';
        form.elements.namedItem('reference').required = isTransfer;
    };

    const resetForm = () => {
        const form = $('#pmForm');
        form.reset();
        // form.reset() đã xóa giá trị file nhưng không xóa custom validity
        const proofInput = form.elements.namedItem('proofImage');
        proofInput.value = '';
        proofInput.setCustomValidity('');
        pendingProof = null;
        const now = new Date();
        const amount = form.elements.namedItem('amount');
        amount.max = bill.remaining;
        amount.value = bill.remaining; // thường cư dân nộp đủ số còn thiếu
        form.elements.namedItem('paidAt').value = localDateTime(now);
        form.elements.namedItem('paidAt').max = localDateTime(now);
        toggleReference(form);
        setConfirming(false);
    };

    // Khi đang xác nhận thì khóa các ô, để nội dung lưu đúng là nội dung đã xem lại
    const setConfirming = (confirming) => {
        const form = $('#pmForm');
        for (const field of form.querySelectorAll('input, select')) field.disabled = confirming;
        $('#pmConfirm').hidden = !confirming;
        $('#pmFormActions').hidden = confirming;
        if (!confirming) pendingBody = null;
    };

    const onFormSubmit = (form) => {
        // Giờ đã trôi từ lúc mở hộp thoại: cập nhật giới hạn "không sau hiện tại" trước khi kiểm (server cũng kiểm)
        form.elements.namedItem('paidAt').max = localDateTime(new Date());

        const proofInput = form.elements.namedItem('proofImage');
        proofInput.setCustomValidity('');
        const file = proofInput.files[0];
        if (file) {
            const allowedTypes = ['image/jpeg', 'image/png', 'image/webp'];
            if (!allowedTypes.includes(file.type)) {
                proofInput.setCustomValidity('Ảnh minh chứng phải là JPG, PNG hoặc WebP.');
            } else if (file.size > 5 * 1024 * 1024) {
                proofInput.setCustomValidity('Ảnh minh chứng không được vượt quá 5 MB.');
            }
        }
        // Không có file thì để thuộc tính required của input tự báo lỗi
        if (!form.reportValidity()) return;
        pendingProof = file ?? null;

        const amount = Number(formValue(form, 'amount'));
        const method = formValue(form, 'method');
        pendingBody = {
            billingPeriodId: bill.billingPeriodId,
            householdId: bill.householdId,
            amount,
            paidAt: new Date(formValue(form, 'paidAt')).toISOString(),
            method,
            reference: formValue(form, 'reference').trim() || null,
            payerName: formValue(form, 'payerName').trim() || null,
            note: formValue(form, 'note').trim() || null
        };

        const after = bill.remaining - amount;
        $('#pmConfirmText').textContent =
            `Ghi nhận ${formatMoney(amount)} đ (${methodLabel(method)}) cho hộ ${bill.householdNumber}, kỳ ${periodName(bill)}, ` +
            `nhận lúc ${formatTime(pendingBody.paidAt)}. ` +
            `Ảnh: ${file.name}. ` +
            (after > 0
                ? `Sau lần này hộ còn thiếu ${formatMoney(after)} đ (nộp một phần).`
                : 'Sau lần này hộ đã nộp đủ kỳ thu.') +
            ' Lần nộp đã ghi không sửa, không xóa được.';
        setConfirming(true);
        $('#pmConfirm').querySelector('[data-action="confirm"]').focus();
    };

    const onConfirm = async (button) => {
        if (!pendingBody || !pendingProof) return;
        const { billingPeriodId, householdId } = pendingBody;
        if (!isSelectedPeriod(billingPeriodId) || billingPeriodId !== collection?.billingPeriodId ||
            billingPeriodId !== bill?.billingPeriodId || householdId !== bill?.householdId) {
            showAlert('Kỳ thu hoặc hộ đã thay đổi. Vui lòng mở lại khoản phải thu.', false, '#pmDialogAlert');
            return;
        }
        const submittedBill = bill;
        const current = () => inRoot(button) && bill === submittedBill && isSelectedPeriod(billingPeriodId);
        button.disabled = true;
        try {
            const formData = new FormData();
            for (const [key, value] of Object.entries(pendingBody)) {
                formData.append(key, value ?? '');
            }
            formData.append('proofImage', pendingProof);
            const response = await api('/api/thu-tien', { method: 'POST', body: formData });
            if (!current() || response.status === 401) return;
            if (!response.ok) {
                setConfirming(false);
                // Dữ liệu có thể vừa đổi (người khác ghi): tải lại để thấy số còn thiếu mới.
                // Tải lại trước rồi mới hiện lỗi, vì openBill ẩn khung thông báo của hộp thoại.
                if (response.status === 409) await openBill(householdId);
                if (!inRoot(button) || !isSelectedPeriod(billingPeriodId) || bill?.householdId !== householdId) return;
                showAlert(messageFor(response, 'Không ghi nhận được lần nộp.'), false, '#pmDialogAlert');
                return;
            }

            const { payment, bill: updated } = response.data;
            showBill(updated);
            resetForm();
            $('#pmDialogAlert').hidden = true;
            const receipt = $('#pmReceipt');
            receipt.textContent =
                `Đã ghi nhận. Biên nhận ${payment.receiptNumber}: ${formatMoney(payment.amount)} đ, ` +
                `${methodLabel(payment.method)}, nhận lúc ${formatTime(payment.paidAt)}. ` +
                (updated.remaining > 0 ? `Còn thiếu ${formatMoney(updated.remaining)} đ.` : 'Hộ đã nộp đủ kỳ thu.');
            receipt.hidden = false;
            await loadCollection();
        } catch {
            if (!current()) return;
            setConfirming(false);
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.', false, '#pmDialogAlert');
        } finally {
            button.disabled = false;
        }
    };

    const onClick = async (event) => {
        const pagerButton = event.target.closest('#pmPrev, #pmNext');
        if (pagerButton && inRoot(pagerButton) && collection) {
            page = Number(pagerButton.dataset.page);
            renderCollection();
            return;
        }

        const button = event.target.closest('[data-action]');
        if (!button || !inRoot(button)) return;

        switch (button.dataset.action) {
            case 'open':
                await openBill(Number(button.dataset.household));
                break;
            case 'confirm':
                await onConfirm(button);
                break;
            case 'edit':
                setConfirming(false);
                break;
            case 'close':
                $('#pmDialog').hidden = true;
                break;
        }
    };

    const onSubmit = (event) => {
        if (!inRoot(event.target)) return;
        if (event.target.getAttribute('id') !== 'pmForm') return;
        event.preventDefault();
        onFormSubmit(event.target);
    };

    const onChange = (event) => {
        const target = event.target;
        if (!inRoot(target)) return;
        const id = target.getAttribute('id');
        if (id === 'pmPageSize') {
            pageSize = Number(target.value);
            page = 1;
            if (collection) renderCollection();
            return;
        }
        if (id === 'pmPeriod') {
            $('#pmDialog').hidden = true;
            bill = null;
            pendingBody = null;
            pendingProof = null;
            page = 1;
            void loadCollection();
        }
        if (id === 'pmStatus' && collection) {
            page = 1;
            renderCollection();
        }
        if (target.form?.getAttribute('id') === 'pmForm' && target.name === 'method') toggleReference(target.form);
        // Chọn lại ảnh thì xóa lỗi cũ để người dùng có thể thử lại
        if (target.form?.getAttribute('id') === 'pmForm' && target.name === 'proofImage') target.setCustomValidity('');
    };

    const onInput = (event) => {
        if (event.target.getAttribute('id') === 'pmSearch' && inRoot(event.target) && collection) {
            page = 1;
            renderCollection();
        }
        if (event.target.form?.getAttribute('id') === 'pmForm' && event.target.name === 'proofImage') {
            event.target.setCustomValidity('');
        }
    };

    const init = () => {
        const root = document.getElementById(rootId);
        if (!root) return;
        if (root !== mountedRoot) {
            mountedRoot = root;
            periods = [];
            collection = null;
            bill = null;
            pendingBody = null;
            pendingProof = null;
            page = 1;
            pageSize = 10;
        }
        if (!bound) {
            document.addEventListener('click', onClick);
            document.addEventListener('submit', onSubmit);
            document.addEventListener('change', onChange);
            document.addEventListener('input', onInput);
            bound = true;
        }
        void loadPeriods();
    };

    // Dự phòng: enhancedload không bắt được trường hợp Blazor thay DOM lúc SSR -> interactive.
    const observeRootChanges = () => {
        if (rootObserver) return;
        rootObserver = new MutationObserver(() => {
            const current = document.getElementById(rootId);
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
