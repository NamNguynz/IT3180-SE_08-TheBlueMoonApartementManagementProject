(() => {
    'use strict';

    const apiRoot = '/api/cong-dong';
    const byId = (id) => document.getElementById(id);
    const cell = (value, className) => {
        const td = document.createElement('td');
        td.textContent = value ?? '';
        if (className) td.className = className;
        return td;
    };
    const button = (text, className, action, id) => {
        const node = document.createElement('button');
        node.type = 'button';
        node.className = className;
        node.textContent = text;
        node.dataset.communityAction = action;
        node.dataset.id = String(id);
        return node;
    };
    const dateTime = (value) => value
        ? new Date(value).toLocaleString('vi-VN', { dateStyle: 'short', timeStyle: 'short' })
        : '—';
    const enumText = (value, labels) => labels[value] || value || '—';

    const noticeAudience = {
        AllResidents: 'Toàn thể cư dân',
        Household: 'Hộ gia đình',
        ManagementBoard: 'Ban quản trị'
    };
    const complaintStatus = {
        Received: 'Đã tiếp nhận',
        InProgress: 'Đang xử lý',
        Resolved: 'Đã giải quyết',
        Rejected: 'Từ chối'
    };
    const facilityStatus = {
        Operational: 'Đang hoạt động',
        NeedsMaintenance: 'Cần bảo trì',
        UnderMaintenance: 'Đang bảo trì',
        OutOfService: 'Ngừng sử dụng'
    };
    const taskStatus = {
        Open: 'Mới mở',
        InProgress: 'Đang xử lý',
        Completed: 'Hoàn thành',
        Cancelled: 'Đã hủy'
    };

    const showMessage = (message, success) => {
        const box = byId('community-message') || byId('rpAlert');
        if (!box) return;
        box.textContent = message;
        box.className = success ? 'alert alert-success' : 'alert alert-warn';
        box.hidden = false;
    };

    const api = async (path, options = {}) => {
        const headers = { Accept: 'application/json', ...(options.headers || {}) };
        let body = options.body;
        if (body && !(body instanceof FormData)) {
            headers['Content-Type'] = 'application/json';
            body = JSON.stringify(body);
        }
        let response;
        try {
            response = await fetch(path, {
                method: options.method || 'GET',
                credentials: 'same-origin',
                headers,
                body
            });
        } catch {
            return { ok: false, status: 0, data: { message: 'Không thể kết nối máy chủ. Vui lòng thử lại.' } };
        }
        if (response.status === 401) {
            window.location.assign('/login');
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await response.json(); } catch { data = null; }
        if (response.status === 403 && data?.code === 'PASSWORD_CHANGE_REQUIRED') {
            window.location.assign('/ho-so');
            return { ok: false, status: 403, data };
        }
        return { ok: response.ok, status: response.status, data };
    };

    const errorMessage = (result, fallback) =>
        result.data?.message || result.data?.title || `${fallback} (HTTP ${result.status}).`;

    const setBusy = async (node, work) => {
        if (node) node.disabled = true;
        try {
            await work();
        } finally {
            if (node) node.disabled = false;
        }
    };

    const appendFiles = (cellNode, urls) => {
        const list = document.createElement('div');
        list.className = 'community-file-list';
        (urls || []).forEach((url, index) => {
            const link = document.createElement('a');
            link.href = url;
            link.textContent = `Tệp ${index + 1}`;
            link.target = '_blank';
            link.rel = 'noopener';
            list.append(link);
        });
        cellNode.append(list);
    };

    const loadPortalSummary = async () => {
        const body = byId('rpNotificationSummaryRows');
        if (!body) return;
        const result = await api(`${apiRoot}/thong-bao`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được thông báo'), false);
            return;
        }
        const notices = result.data || [];
        body.replaceChildren(...notices.slice(0, 5).map((notice) => {
            const row = document.createElement('tr');
            row.append(cell(dateTime(notice.publishedAt)), cell(notice.title), cell(notice.content, 'community-content-cell'));
            return row;
        }));
        const empty = byId('rpNotificationSummaryEmpty');
        if (empty) empty.hidden = notices.length > 0;
    };

    const loadResidentNotifications = async () => {
        const body = byId('resident-notification-rows');
        if (!body) return;
        const result = await api(`${apiRoot}/thong-bao`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được thông báo'), false);
            return;
        }
        const rows = (result.data || []).map((notice) => {
            const row = document.createElement('tr');
            row.append(
                cell(dateTime(notice.publishedAt)),
                cell(notice.title),
                cell(notice.content, 'community-content-cell'),
                cell(noticeAudience[notice.audience] + (notice.householdNumber ? ` · ${notice.householdNumber}` : '')),
                cell(notice.isRead ? 'Đã đọc' : 'Chưa đọc'));
            const action = document.createElement('td');
            if (!notice.isRead) action.append(button('Đánh dấu đã đọc', 'btn-link', 'read-notice', notice.id));
            row.append(action);
            return row;
        });
        body.replaceChildren(...rows);
        const empty = byId('resident-notifications-empty');
        if (empty) empty.hidden = rows.length > 0;
    };

    const complaintRow = (complaint, isAdmin) => {
        const row = document.createElement('tr');
        row.append(cell(complaint.code));
        if (isAdmin) {
            row.append(cell(complaint.householdNumber), cell(complaint.createdBy));
        } else {
            row.append(cell(dateTime(complaint.createdAt)));
        }
        row.append(
            cell(complaint.type),
            cell(complaint.content, 'community-content-cell'));
        const files = document.createElement('td');
        appendFiles(files, complaint.attachments);
        row.append(files);

        if (isAdmin) {
            row.append(cell(dateTime(complaint.createdAt)));
            const statusCell = document.createElement('td');
            const status = document.createElement('select');
            status.dataset.complaintStatus = '';
            Object.entries(complaintStatus).forEach(([value, label]) => {
                const option = document.createElement('option');
                option.value = value;
                option.textContent = label;
                option.selected = value === complaint.status;
                status.append(option);
            });
            statusCell.append(status);
            row.append(statusCell);

            const replyCell = document.createElement('td');
            const reply = document.createElement('textarea');
            reply.rows = 2;
            reply.maxLength = 2000;
            reply.value = complaint.reply || '';
            reply.dataset.complaintReply = '';
            replyCell.append(reply);
            row.append(replyCell);
            const action = document.createElement('td');
            action.append(button('Lưu', 'btn-approve', 'review-complaint', complaint.id));
            row.append(action);
        } else {
            row.append(cell(complaintStatus[complaint.status] || complaint.status), cell(complaint.reply || 'Chưa có phản hồi.'));
        }
        return row;
    };

    const loadComplaints = async (isAdmin) => {
        const body = byId(isAdmin ? 'admin-complaint-rows' : 'resident-complaint-rows');
        if (!body) return;
        const result = await api(`${apiRoot}/phan-anh`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được phản ánh'), false);
            return;
        }
        const complaints = result.data || [];
        body.replaceChildren(...complaints.map((item) => complaintRow(item, isAdmin)));
        const empty = byId(isAdmin ? 'admin-complaints-empty' : 'resident-complaints-empty');
        if (empty) empty.hidden = complaints.length > 0;
    };

    const campaignRow = (campaign, isAdmin) => {
        const row = document.createElement('tr');
        const title = document.createElement('td');
        const heading = document.createElement('strong');
        heading.textContent = campaign.title;
        const description = document.createElement('p');
        description.className = 'muted small';
        description.textContent = campaign.description || '';
        title.append(heading, description);
        row.append(title, cell(`${dateTime(campaign.startsAt)} – ${dateTime(campaign.endsAt)}`));

        const startsInFuture = Date.now() < Date.parse(campaign.startsAt);
        const status = campaign.isClosed ? 'Đã đóng'
            : campaign.hasVoted ? 'Hộ đã bỏ phiếu'
                : campaign.canVote ? 'Đang mở'
                    : startsInFuture ? 'Chưa đến giờ mở'
                        : 'Không đủ điều kiện';
        row.append(cell(status));

        if (isAdmin) {
            row.append(cell(campaign.totalVotes ?? 0));
            const action = document.createElement('td');
            if (!campaign.isClosed) action.append(button('Đóng chiến dịch', 'btn-link', 'close-vote', campaign.id));
            row.append(action);
            return row;
        }

        const action = document.createElement('td');
        if (campaign.canVote) {
            const form = document.createElement('form');
            form.dataset.ballotForm = '';
            form.dataset.campaignId = String(campaign.id);
            const select = document.createElement('select');
            select.name = 'optionId';
            select.required = true;
            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = 'Chọn phương án';
            placeholder.disabled = true;
            placeholder.selected = true;
            select.append(placeholder);
            campaign.options.forEach((item) => {
                const option = document.createElement('option');
                option.value = String(item.id);
                option.textContent = item.label;
                select.append(option);
            });
            const submit = document.createElement('button');
            submit.type = 'submit';
            submit.className = 'btn-approve';
            submit.textContent = 'Bỏ phiếu';
            form.append(select, submit);
            action.append(form);
        } else {
            action.textContent = campaign.hasVoted
                ? 'Đã ghi nhận một phiếu cho hộ này.'
                : startsInFuture
                    ? 'Chiến dịch chưa đến thời gian bắt đầu.'
                    : 'Chỉ chủ hộ đã liên kết mới được bỏ phiếu.';
        }
        row.append(action);
        return row;
    };

    const drawCampaignResults = (containerId, campaigns) => {
        const container = byId(containerId);
        if (!container) return;
        if (window.BlueMoonCharts) {
            campaigns.forEach((campaign) => window.BlueMoonCharts.destroy(`community-vote-${campaign.id}`));
        }
        const cards = campaigns.filter((campaign) => campaign.totalVotes !== null);
        container.replaceChildren(...cards.map((campaign) => {
            const card = document.createElement('section');
            card.className = 'community-chart-card';
            const heading = document.createElement('h3');
            heading.textContent = `${campaign.title} · ${campaign.totalVotes} phiếu`;
            const chartWrap = document.createElement('div');
            chartWrap.className = 'community-chart';
            const canvas = document.createElement('canvas');
            canvas.id = `community-vote-${campaign.id}`;
            canvas.setAttribute('aria-label', `Kết quả biểu quyết ${campaign.title}`);
            chartWrap.append(canvas);
            card.append(heading, chartWrap);
            return card;
        }));
        if (!window.BlueMoonCharts) return;
        cards.forEach((campaign) => {
            window.BlueMoonCharts.draw(
                `community-vote-${campaign.id}`,
                window.BlueMoonCharts.doughnut(
                    campaign.options.map((option) => option.label),
                    campaign.options.map((option) => option.votes || 0)));
        });
    };

    const loadVoteCampaigns = async (isAdmin) => {
        const body = byId(isAdmin ? 'admin-vote-rows' : 'resident-vote-rows');
        if (!body) return;
        const result = await api(`${apiRoot}/bieu-quyet`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được chiến dịch biểu quyết'), false);
            return;
        }
        const campaigns = result.data || [];
        body.replaceChildren(...campaigns.map((campaign) => campaignRow(campaign, isAdmin)));
        const empty = byId('resident-votes-empty');
        if (empty) empty.hidden = campaigns.length > 0;
        drawCampaignResults(isAdmin ? 'admin-vote-charts' : 'resident-vote-charts', campaigns);
    };

    const fillHouseholds = async () => {
        const select = byId('admin-notification-household');
        if (!select) return;
        const result = await api(`${apiRoot}/ho-gia-dinh`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được danh sách hộ'), false);
            return;
        }
        select.replaceChildren();
        (result.data || []).forEach((household) => {
            const option = document.createElement('option');
            option.value = String(household.id);
            option.textContent = household.householdNumber;
            select.append(option);
        });
    };

    const loadAdminNotifications = async () => {
        const body = byId('admin-notification-rows');
        if (!body) return;
        const result = await api(`${apiRoot}/thong-bao`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được thông báo'), false);
            return;
        }
        body.replaceChildren(...(result.data || []).map((notice) => {
            const row = document.createElement('tr');
            row.append(
                cell(dateTime(notice.publishedAt)),
                cell(notice.title),
                cell(notice.content, 'community-content-cell'),
                cell(noticeAudience[notice.audience]),
                cell(notice.householdNumber || '—'),
                cell(notice.isRead ? 'Đã đọc' : 'Chưa đọc'));
            const action = document.createElement('td');
            if (!notice.isRead) action.append(button('Đánh dấu đã đọc', 'btn-link', 'read-notice', notice.id));
            row.append(action);
            return row;
        }));
    };

    const loadFacilities = async () => {
        const body = byId('admin-facility-rows');
        if (!body) return;
        const result = await api(`${apiRoot}/co-so-vat-chat`);
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không tải được hạng mục CSVC'), false);
            return;
        }
        const items = result.data || [];
        body.replaceChildren(...items.map((item) => {
            const row = document.createElement('tr');
            row.append(cell(item.code), cell(item.name), cell(facilityStatus[item.status] || item.status), cell(item.note));
            const taskCell = document.createElement('td');
            const taskList = document.createElement('ul');
            (item.maintenanceTasks || []).forEach((task) => {
                const li = document.createElement('li');
                li.textContent = `${taskStatus[task.status] || task.status} · ${task.assignee || 'Chưa phân công'} · ${dateTime(task.updatedAt)}${task.note ? ` · ${task.note}` : ''}`;
                taskList.append(li);
            });
            taskCell.append(taskList);
            const form = document.createElement('form');
            form.className = 'community-task-form';
            form.dataset.maintenanceForm = '';
            form.dataset.itemId = String(item.id);
            const status = document.createElement('select');
            status.name = 'status';
            Object.entries(taskStatus).forEach(([value, label]) => {
                const option = document.createElement('option');
                option.value = value;
                option.textContent = label;
                status.append(option);
            });
            const assignee = document.createElement('input');
            assignee.name = 'assignee';
            assignee.maxLength = 100;
            assignee.placeholder = 'Người phụ trách';
            const note = document.createElement('textarea');
            note.name = 'note';
            note.maxLength = 2000;
            note.placeholder = 'Ghi chú công việc';
            const submit = document.createElement('button');
            submit.type = 'submit';
            submit.className = 'btn-link';
            submit.textContent = 'Ghi nhận công việc';
            form.append(status, assignee, note, submit);
            taskCell.append(form);
            row.append(taskCell);
            const actions = document.createElement('td');
            actions.append(button('Sửa', 'btn-link', 'edit-facility', item.id));
            row.append(actions);
            row.dataset.facility = JSON.stringify(item);
            return row;
        }));
        const empty = byId('admin-facilities-empty');
        if (empty) empty.hidden = items.length > 0;
    };

    const submitJsonForm = async (form, path, method, getBody, successText, refresh) => {
        if (!form.reportValidity()) return;
        const result = await api(path, { method, body: getBody() });
        if (!result.ok) {
            showMessage(errorMessage(result, 'Không lưu được dữ liệu'), false);
            return;
        }
        form.reset();
        showMessage(successText, true);
        await refresh();
    };

    const onSubmit = async (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;

        if (form.id === 'resident-complaint-form') {
            event.preventDefault();
            if (!form.reportValidity()) return;
            const buttonNode = form.querySelector('button[type="submit"]');
            await setBusy(buttonNode, async () => {
                const result = await api(`${apiRoot}/phan-anh`, { method: 'POST', body: new FormData(form) });
                if (!result.ok) {
                    showMessage(errorMessage(result, 'Không gửi được phản ánh'), false);
                    return;
                }
                form.reset();
                showMessage(`Đã gửi phản ánh. Mã tra cứu: ${result.data.code}`, true);
                await loadComplaints(false);
            });
            return;
        }

        if (form.id === 'admin-notification-form') {
            event.preventDefault();
            const audience = form.elements.namedItem('audience').value;
            await submitJsonForm(form, `${apiRoot}/thong-bao`, 'POST', () => ({
                title: form.elements.namedItem('title').value,
                content: form.elements.namedItem('content').value,
                audience,
                householdId: audience === 'Household'
                    ? Number(form.elements.namedItem('householdId').value) || null
                    : null
            }), 'Đã phát hành thông báo.', loadAdminNotifications);
            return;
        }

        if (form.id === 'admin-vote-form') {
            event.preventDefault();
            if (!form.reportValidity()) return;
            const startsAt = new Date(form.elements.namedItem('startsAt').value);
            const endsAt = new Date(form.elements.namedItem('endsAt').value);
            await submitJsonForm(form, `${apiRoot}/bieu-quyet`, 'POST', () => ({
                title: form.elements.namedItem('title').value,
                description: form.elements.namedItem('description').value,
                startsAt: startsAt.toISOString(),
                endsAt: endsAt.toISOString(),
                options: form.elements.namedItem('options').value.split(/\r?\n/).map((x) => x.trim()).filter(Boolean)
            }), 'Đã phát hành chiến dịch biểu quyết.', () => loadVoteCampaigns(true));
            return;
        }

        if (form.id === 'admin-facility-form') {
            event.preventDefault();
            const itemId = form.dataset.itemId;
            const path = itemId ? `${apiRoot}/co-so-vat-chat/${itemId}` : `${apiRoot}/co-so-vat-chat`;
            const method = itemId ? 'PUT' : 'POST';
            await submitJsonForm(form, path, method, () => ({
                code: form.elements.namedItem('code').value,
                name: form.elements.namedItem('name').value,
                status: form.elements.namedItem('status').value,
                note: form.elements.namedItem('note').value || null
            }), itemId ? 'Đã cập nhật hạng mục.' : 'Đã thêm hạng mục.', loadFacilities);
            resetFacilityForm();
            return;
        }

        if (form.matches('[data-ballot-form]')) {
            event.preventDefault();
            if (!form.reportValidity()) return;
            const campaignId = form.dataset.campaignId;
            const result = await api(`${apiRoot}/bieu-quyet/${campaignId}/phieu`, {
                method: 'POST',
                body: { optionId: Number(form.elements.namedItem('optionId').value) }
            });
            if (!result.ok) {
                showMessage(errorMessage(result, 'Không ghi nhận được phiếu'), false);
                return;
            }
            showMessage('Phiếu của hộ đã được ghi nhận.', true);
            await loadVoteCampaigns(false);
        }

        if (form.matches('[data-maintenance-form]')) {
            event.preventDefault();
            const itemId = form.dataset.itemId;
            const result = await api(`${apiRoot}/co-so-vat-chat/${itemId}/bao-tri`, {
                method: 'POST',
                body: {
                    status: form.elements.namedItem('status').value,
                    assignee: form.elements.namedItem('assignee').value || null,
                    note: form.elements.namedItem('note').value || null
                }
            });
            if (!result.ok) {
                showMessage(errorMessage(result, 'Không lưu được công việc bảo trì'), false);
                return;
            }
            showMessage('Đã ghi nhận công việc bảo trì.', true);
            await loadFacilities();
        }
    };

    const resetFacilityForm = () => {
        const form = byId('admin-facility-form');
        if (!form) return;
        delete form.dataset.itemId;
        const submit = byId('admin-facility-submit');
        if (submit) submit.textContent = 'Thêm hạng mục';
        const cancel = byId('admin-facility-cancel');
        if (cancel) cancel.hidden = true;
    };

    const onClick = async (event) => {
        const action = event.target.closest?.('[data-community-action]');
        if (!action) return;
        const id = action.dataset.id;
        if (action.dataset.communityAction === 'read-notice') {
            const result = await api(`${apiRoot}/thong-bao/${id}/da-doc`, { method: 'POST' });
            if (!result.ok) showMessage(errorMessage(result, 'Không cập nhật được trạng thái đọc'), false);
            else {
                if (byId('resident-notification-rows')) await loadResidentNotifications();
                if (byId('admin-notification-rows')) await loadAdminNotifications();
                window.refreshNotificationBadge?.();
            }
        } else if (action.dataset.communityAction === 'review-complaint') {
            const row = action.closest('tr');
            const result = await api(`${apiRoot}/phan-anh/${id}`, {
                method: 'PUT',
                body: {
                    status: row.querySelector('[data-complaint-status]').value,
                    reply: row.querySelector('[data-complaint-reply]').value || null
                }
            });
            if (!result.ok) showMessage(errorMessage(result, 'Không lưu được phản hồi'), false);
            else {
                showMessage('Đã cập nhật trạng thái và phản hồi.', true);
                await loadComplaints(true);
            }
        } else if (action.dataset.communityAction === 'close-vote') {
            const result = await api(`${apiRoot}/bieu-quyet/${id}/dong`, { method: 'POST' });
            if (!result.ok) showMessage(errorMessage(result, 'Không đóng được chiến dịch'), false);
            else {
                showMessage('Đã đóng chiến dịch và công bố kết quả.', true);
                await loadVoteCampaigns(true);
            }
        } else if (action.dataset.communityAction === 'edit-facility') {
            const item = JSON.parse(action.closest('tr').dataset.facility);
            const form = byId('admin-facility-form');
            form.dataset.itemId = String(item.id);
            form.elements.namedItem('code').value = item.code;
            form.elements.namedItem('name').value = item.name;
            form.elements.namedItem('status').value = item.status;
            form.elements.namedItem('note').value = item.note || '';
            byId('admin-facility-submit').textContent = 'Lưu hạng mục';
            byId('admin-facility-cancel').hidden = false;
            form.scrollIntoView({ behavior: 'smooth', block: 'center' });
        }
    };

    const onChange = (event) => {
        if (event.target.id === 'admin-notification-audience') {
            const label = byId('admin-notification-household-label');
            if (label) label.hidden = event.target.value !== 'Household';
        }
    };

    const load = async () => {
        if (byId('rpNotificationSummaryRows')) await loadPortalSummary();
        // Mỗi khối tự tải theo phần tử của mình: trang Thông báo/Phản ánh/Biểu quyết đã tách riêng.
        if (byId('resident-notifications')) await loadResidentNotifications();
        if (byId('resident-complaints')) await loadComplaints(false);
        if (byId('resident-votes')) await loadVoteCampaigns(false);
        if (byId('community-admin-page')) {
            await Promise.all([fillHouseholds(), loadAdminNotifications(), loadComplaints(true)]);
        }
        if (byId('vote-admin-page')) await loadVoteCampaigns(true);
        if (byId('facility-admin-page')) await loadFacilities();
    };

    document.addEventListener('submit', onSubmit);
    document.addEventListener('click', onClick);
    document.addEventListener('change', onChange);
    document.addEventListener('click', (event) => {
        if (event.target.id === 'admin-facility-cancel') {
            byId('admin-facility-form')?.reset();
            resetFacilityForm();
        }
    });

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
