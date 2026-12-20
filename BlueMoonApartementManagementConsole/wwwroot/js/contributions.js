// Trang Đợt đóng góp tự nguyện (PBI-012). Quy tắc nằm ở ContributionService; file này chỉ hiện danh sách đợt,
// form tạo đợt (chỉ BQT thấy), hộp thoại ghi nhận đóng góp (có bước xác nhận) và gọi API api/dong-gop.
(() => {
    const rootId = 'contributions';
    let campaigns = [];
    let households = [];      // danh sách hộ cho ô chọn, tải một lần
    let detail = null;        // đợt đang mở hộp thoại
    let pendingBody = null;   // nội dung đã nhập, chờ xác nhận
    let pendingProof = null;  // ảnh minh chứng đã chọn, chờ xác nhận
    // Listener gắn trên document để không mất khi Blazor thay DOM; mountedRoot dùng để nhận ra lần mount mới.
    let bound = false;
    let mountedRoot = null;
    let rootObserver = null;

    const inRoot = (node) => Boolean(node && document.getElementById(rootId)?.contains(node));

    const $ = (selector) => document.querySelector(`#${rootId} ${selector}`);
    const formValue = (form, name) => form.elements.namedItem(name).value;

    const pad = (n) => String(n).padStart(2, '0');
    const formatMoney = (value) => Number(value).toLocaleString('vi-VN');
    const formatTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
        : '';
    const formatDate = (value) => {
        if (!value) return '';
        const [year, month, day] = value.slice(0, 10).split('-');
        return `${day}/${month}/${year}`;
    };
    const localDateTime = (date) =>
        `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
    const dateRange = (campaign) => `${formatDate(campaign.startDate)} – ${formatDate(campaign.endDate)}`;

    // Nhãn lấy từ datalist (trang sinh ra từ PaymentLabels.cs, ContributionLabels.cs)
    const labels = (selector) => Object.fromEntries([...$(selector).options].map((o) => [o.value, o.textContent.trim()]));
    const methodLabel = (method) => labels('#dgMethodLabels')[method] ?? method;
    const statusLabel = (status) => labels('#dgStatusLabels')[status] ?? status;
    const statusBadgeClass = (status) => ({
        SapDienRa: 'badge badge-warn',
        DangDienRa: 'badge badge-ok',
        DaKetThuc: 'badge badge-muted'
    })[status] ?? 'badge';

    const showAlert = (message, success = false, selector = '#dgAlert') => {
        const alert = $(selector);
        alert.textContent = message;
        alert.classList.toggle('alert-success', success);
        alert.hidden = false;
        alert.scrollIntoView?.({ behavior: 'smooth', block: 'nearest' });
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
        if (response.status === 403) return 'Tài khoản hiện tại không có quyền thực hiện thao tác này.';
        if (response.status >= 500) return `Máy chủ gặp lỗi khi xử lý yêu cầu (${response.status}).`;
        return `${fallback} (HTTP ${response.status}).`;
    };

    const cell = (text, className) => {
        const td = document.createElement('td');
        td.textContent = text;
        if (className) td.className = className;
        return td;
    };

    // ---- Danh sách đợt ----

    const loadCampaigns = async () => {
        try {
            const response = await api('/api/dong-gop');
            if (response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được danh sách đợt đóng góp.'));
                return;
            }
            campaigns = response.data ?? [];
            renderCampaigns();
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    const renderCampaigns = () => {
        $('#dgCampaigns').replaceChildren(...campaigns.map((campaign) => {
            const row = document.createElement('tr');
            const badge = document.createElement('span');
            badge.className = statusBadgeClass(campaign.status);
            badge.textContent = statusLabel(campaign.status);
            const statusCell = document.createElement('td');
            statusCell.append(badge);

            const actions = document.createElement('td');
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn-link';
            button.dataset.action = 'open';
            button.dataset.campaign = campaign.id;
            button.textContent = campaign.status === 'SapDienRa' ? 'Xem' : 'Xem / ghi nhận';
            actions.append(button);

            row.append(
                cell(campaign.name),
                cell(dateRange(campaign)),
                statusCell,
                cell(campaign.targetAmount == null ? '—' : formatMoney(campaign.targetAmount), 'num'),
                cell(formatMoney(campaign.totalAmount), 'num'),
                cell(String(campaign.householdCount), 'num'),
                actions);
            return row;
        }));
        $('#dgEmpty').hidden = campaigns.length > 0;
    };

    // ---- Tạo đợt (chỉ BQT thấy form) ----

    const onCreate = async (form) => {
        if (!form.reportValidity()) return;
        const submit = form.querySelector('[type="submit"]');
        const target = formValue(form, 'targetAmount').trim();
        const body = {
            name: formValue(form, 'name').trim(),
            description: formValue(form, 'description').trim() || null,
            startDate: formValue(form, 'startDate'),
            endDate: formValue(form, 'endDate'),
            targetAmount: target ? Number(target) : null
        };
        if (submit) submit.disabled = true;
        try {
            const response = await api('/api/dong-gop', { method: 'POST', body });
            if (response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tạo được đợt đóng góp.'));
                return;
            }
            form.reset();
            showAlert(`Đã tạo đợt "${response.data.name}" (${dateRange(response.data)}).`, true);
            await loadCampaigns();
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        } finally {
            if (submit) submit.disabled = false;
        }
    };

    // ---- Hộp thoại đợt và ghi nhận ----

    // Kế toán không xem được api/can-ho nên dùng danh sách hộ của trang Kỳ thu (policy TaiChinh)
    const loadHouseholds = async () => {
        if (households.length > 0) return true;
        const response = await api('/api/ky-thu/ho-gia-dinh');
        if (response.status === 401) return false;
        if (!response.ok) {
            showAlert(messageFor(response, 'Không tải được danh sách hộ.'), false, '#dgDialogAlert');
            return false;
        }
        households = [...(response.data ?? [])].sort((a, b) =>
            a.apartmentCode.localeCompare(b.apartmentCode, 'vi', { numeric: true }));
        const select = $('#dgForm').elements.namedItem('householdId');
        const placeholder = document.createElement('option');
        placeholder.value = '';
        placeholder.textContent = '-- Chọn hộ --';
        select.replaceChildren(placeholder, ...households.map((household) => {
            const option = document.createElement('option');
            option.value = household.householdId;
            option.textContent = `Căn ${household.apartmentCode} · hộ ${household.householdNumber}`;
            return option;
        }));
        return true;
    };

    const openCampaign = async (campaignId) => {
        try {
            const response = await api(`/api/dong-gop/${campaignId}`);
            if (response.status === 401) return;
            if (!response.ok) {
                showAlert(messageFor(response, 'Không tải được đợt đóng góp.'));
                return;
            }
            $('#dgReceipt').hidden = true;
            $('#dgDialogAlert').hidden = true;
            $('#dgDialog').hidden = false;
            showDetail(response.data);
            if (detail.campaign.status !== 'SapDienRa' && await loadHouseholds()) {
                resetForm();
                $('#dgForm').elements.namedItem('householdId').focus?.();
            }
        } catch {
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.');
        }
    };

    const showDetail = (data) => {
        detail = data;
        const campaign = detail.campaign;
        $('#dgDialogPeriod').textContent = `${statusLabel(campaign.status)} · ${dateRange(campaign)}`;
        $('#dgDialogTitle').textContent = campaign.name;
        $('#dgDescription').textContent = campaign.description ?? '';
        $('#dgDescription').hidden = !campaign.description;
        $('#dgTotal').textContent = `${formatMoney(campaign.totalAmount)} đ`;
        $('#dgTarget').textContent = campaign.targetAmount == null
            ? 'Không đặt'
            : `${formatMoney(campaign.targetAmount)} đ`;
        $('#dgHouseholds').textContent = `${campaign.householdCount} hộ (${campaign.contributionCount} lần)`;

        $('#dgContributions').replaceChildren(...detail.contributions.map((contribution) => {
            const row = document.createElement('tr');
            const proofCell = document.createElement('td');
            if (contribution.proofImageUrl) {
                const proofLink = document.createElement('a');
                proofLink.href = contribution.proofImageUrl;
                proofLink.target = '_blank';
                proofLink.rel = 'noopener noreferrer';
                proofLink.className = 'pm-proof-link';
                proofLink.textContent = 'Xem ảnh';
                proofCell.append(proofLink);
            } else {
                proofCell.textContent = 'Không có ảnh';
            }
            row.append(
                cell(contribution.receiptNumber),
                cell(`Căn ${contribution.apartmentCode} · ${contribution.householdNumber}`),
                cell(formatTime(contribution.contributedAt)),
                cell(formatMoney(contribution.amount), 'num'),
                cell(methodLabel(contribution.method)),
                cell(contribution.reference ?? ''),
                cell(contribution.contributorName ?? ''),
                proofCell,
                cell(`${contribution.recordedBy} · ${formatTime(contribution.recordedAt)}`));
            return row;
        }));
        $('#dgContributionsEmpty').hidden = detail.contributions.length > 0;

        // Đợt chưa bắt đầu thì chưa có ngày nhận tiền hợp lệ nào
        const notStarted = campaign.status === 'SapDienRa';
        $('#dgForm').hidden = notStarted;
        $('#dgNotStarted').hidden = !notStarted;
    };

    // Thời điểm nhận tiền phải nằm trong thời gian của đợt và không sau hiện tại (server cũng kiểm)
    const contributedAtBounds = () => {
        const now = new Date();
        const end = new Date(`${detail.campaign.endDate}T23:59`);
        return {
            min: `${detail.campaign.startDate}T00:00`,
            max: localDateTime(end < now ? end : now),
            fallback: end < now ? end : now
        };
    };

    // Chuyển khoản thì bắt buộc mã giao dịch / nội dung để đối chiếu (server cũng kiểm)
    const toggleReference = (form) => {
        form.elements.namedItem('reference').required = formValue(form, 'method') === 'ChuyenKhoan';
    };

    const resetForm = () => {
        const form = $('#dgForm');
        form.reset();
        const proofInput = form.elements.namedItem('proofImage');
        proofInput.value = '';
        proofInput.setCustomValidity('');
        pendingProof = null;
        const bounds = contributedAtBounds();
        const contributedAt = form.elements.namedItem('contributedAt');
        contributedAt.min = bounds.min;
        contributedAt.max = bounds.max;
        contributedAt.value = localDateTime(bounds.fallback);
        toggleReference(form);
        setConfirming(false);
    };

    // Khi đang xác nhận thì khóa các ô, để nội dung lưu đúng là nội dung đã xem lại
    const setConfirming = (confirming) => {
        const form = $('#dgForm');
        for (const field of form.querySelectorAll('input, select')) field.disabled = confirming;
        $('#dgConfirm').hidden = !confirming;
        $('#dgFormActions').hidden = confirming;
        if (!confirming) pendingBody = null;
    };

    const onFormSubmit = (form) => {
        form.elements.namedItem('contributedAt').max = contributedAtBounds().max;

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

        const householdId = Number(formValue(form, 'householdId'));
        const household = households.find((h) => h.householdId === householdId);
        const amount = Number(formValue(form, 'amount'));
        const method = formValue(form, 'method');
        pendingBody = {
            householdId,
            amount,
            contributedAt: new Date(formValue(form, 'contributedAt')).toISOString(),
            method,
            reference: formValue(form, 'reference').trim() || null,
            contributorName: formValue(form, 'contributorName').trim() || null,
            note: formValue(form, 'note').trim() || null
        };

        $('#dgConfirmText').textContent =
            `Ghi nhận ${formatMoney(amount)} đ (${methodLabel(method)}) của ` +
            `${household ? `căn ${household.apartmentCode} · hộ ${household.householdNumber}` : 'hộ đã chọn'} ` +
            `cho đợt "${detail.campaign.name}", nhận lúc ${formatTime(pendingBody.contributedAt)}. ` +
            `Ảnh: ${file?.name ?? ''}. Lần đóng góp đã ghi không sửa, không xóa được.`;
        setConfirming(true);
        $('#dgConfirm').querySelector('[data-action="confirm"]')?.focus?.();
    };

    const onConfirm = async (button) => {
        if (!pendingBody || !pendingProof) return;
        button.disabled = true;
        try {
            const formData = new FormData();
            for (const [key, value] of Object.entries(pendingBody)) {
                formData.append(key, value ?? '');
            }
            formData.append('proofImage', pendingProof);
            const response = await api(`/api/dong-gop/${detail.campaign.id}/ghi-nhan`, { method: 'POST', body: formData });
            if (response.status === 401) return;
            if (!response.ok) {
                setConfirming(false);
                showAlert(messageFor(response, 'Không ghi nhận được lần đóng góp.'), false, '#dgDialogAlert');
                return;
            }

            const { contribution, campaign: updated } = response.data;
            showDetail(updated);
            resetForm();
            $('#dgDialogAlert').hidden = true;
            const receipt = $('#dgReceipt');
            receipt.textContent =
                `Đã ghi nhận. Biên nhận ${contribution.receiptNumber}: ${formatMoney(contribution.amount)} đ ` +
                `của căn ${contribution.apartmentCode}, ${methodLabel(contribution.method)}, ` +
                `nhận lúc ${formatTime(contribution.contributedAt)}.`;
            receipt.hidden = false;
            await loadCampaigns();
        } catch {
            setConfirming(false);
            showAlert('Không thể kết nối máy chủ. Vui lòng thử lại.', false, '#dgDialogAlert');
        } finally {
            button.disabled = false;
        }
    };

    const onClick = async (event) => {
        const button = event.target.closest('[data-action]');
        if (!button || !inRoot(button)) return;

        switch (button.dataset.action) {
            case 'open':
                await openCampaign(Number(button.dataset.campaign));
                break;
            case 'confirm':
                await onConfirm(button);
                break;
            case 'edit':
                setConfirming(false);
                break;
            case 'close':
                $('#dgDialog').hidden = true;
                break;
        }
    };

    const onSubmit = (event) => {
        if (!inRoot(event.target)) return;
        const id = event.target.getAttribute('id');
        if (id !== 'dgForm' && id !== 'dgCreateForm') return;
        event.preventDefault();
        if (id === 'dgCreateForm') void onCreate(event.target);
        else onFormSubmit(event.target);
    };

    const onChange = (event) => {
        const target = event.target;
        if (!inRoot(target) || target.form?.getAttribute('id') !== 'dgForm') return;
        if (target.name === 'method') toggleReference(target.form);
        // Chọn lại ảnh thì xóa lỗi cũ để người dùng có thể thử lại
        if (target.name === 'proofImage') target.setCustomValidity('');
    };

    const init = () => {
        const root = document.getElementById(rootId);
        if (!root) return;
        if (root !== mountedRoot) {
            mountedRoot = root;
            campaigns = [];
            households = [];
            detail = null;
            pendingBody = null;
            pendingProof = null;
        }
        if (!bound) {
            document.addEventListener('click', onClick);
            document.addEventListener('submit', onSubmit);
            document.addEventListener('change', onChange);
            bound = true;
        }
        void loadCampaigns();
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
