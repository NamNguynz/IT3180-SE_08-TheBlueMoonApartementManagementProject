// Trang Gửi xe (/dich-vu/gui-xe, PBI-039): lưới chỗ đỗ (tô, kéo tô, gán hộ), phương tiện, loại xe, phí gửi xe.
// Script nạp một lần ở App.razor; sự kiện gắn một lần vào document, dữ liệu nạp lại mỗi lần Blazor chuyển trang.
// Phần tử chỉnh sửa chỉ có trong HTML của BQT (QuanTriHeThong); Kế toán chỉ xem.
(() => {
    const API = '/api/gui-xe';
    // Khoản thu thuộc module Billing: tab Phí gửi xe đọc và ghi qua API khoản thu
    const FEE_API = '/api/khoan-thu';
    const MIN_CELL = 28;
    const MAX_CELL = 64;

    const el = (id) => document.getElementById(id);
    const root = () => el('parkingPage');
    const canEdit = () => el('pkVehicleForm') !== null;

    // Số lần nạp trang: kết quả của lần nạp cũ (đã chuyển trang) bị bỏ
    let generation = 0;
    let state = freshState();

    function freshState() {
        return {
            zones: [], types: [], households: [], vehicles: [],
            zone: null, mode: 'ChoGuiXe', pending: new Map(), cells: new Map(),
            painting: false, assignSlot: null, editing: null, saving: false,
            // null = tab Phí gửi xe chưa được mở
            fees: null, feeType: null, feeItem: null
        };
    }

    // ===== Gọi API và thông báo =====

    const api = async (url, { method = 'GET', body } = {}) => {
        const headers = { Accept: 'application/json' };
        if (body !== undefined) headers['Content-Type'] = 'application/json';
        const res = await fetch(url, {
            method,
            credentials: 'same-origin',
            headers,
            body: body === undefined ? undefined : JSON.stringify(body)
        });
        if (res.status === 401) {
            window.redirectToLogin();
            return { ok: false, status: 401, data: null };
        }
        let data = null;
        try { data = await res.json(); } catch { /* không phải JSON */ }
        return { ok: res.ok, status: res.status, data };
    };

    const showAlert = (message, success = false) => {
        const box = el('pkAlert');
        if (!box) return;
        box.className = success ? 'alert alert-success' : 'alert';
        box.textContent = message;
        box.hidden = false;
    };
    const hideAlert = () => {
        const box = el('pkAlert');
        if (box) box.hidden = true;
    };
    const failure = (result, fallback) => showAlert(result.data?.message ?? fallback);

    // ===== Phần tử dùng chung =====

    const option = (value, text, disabled = false) => {
        const node = document.createElement('option');
        node.value = String(value);
        node.textContent = text;
        node.disabled = disabled;
        return node;
    };
    const fill = (select, options, selected = '') => {
        select.replaceChildren(...options);
        select.value = String(selected ?? '');
    };
    const cell = (text) => {
        const td = document.createElement('td');
        td.textContent = text;
        return td;
    };
    const button = (text, data, className = 'btn-secondary') => {
        const node = document.createElement('button');
        node.type = 'button';
        node.className = className;
        node.textContent = text;
        Object.assign(node.dataset, data);
        return node;
    };
    const actionsCell = (buttons) => {
        const td = document.createElement('td');
        td.append(...buttons);
        return td;
    };
    const badge = (text, kind) => {
        const span = document.createElement('span');
        span.className = `badge ${kind}`;
        span.textContent = text;
        return span;
    };
    const field = (form, name) => form.elements.namedItem(name);

    // ===== Chuyển tab =====

    const switchTab = (tabId) => {
        const page = root();
        if (!page) return;
        page.querySelectorAll('[data-pk-tab]').forEach((tab) => {
            const active = tab.dataset.pkTab === tabId;
            tab.classList.toggle('is-active', active);
            tab.setAttribute('aria-selected', String(active));
        });
        page.querySelectorAll('.tab-panel').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === tabId);
        });
        // Đọc lại mỗi lần mở tab: khoản thu có thể vừa được sửa ở trang Khoản thu
        if (tabId === 'pkTabFees') return loadFees();
    };

    // ===== Lưới chỗ đỗ =====

    const STATUS_LABEL = { Trong: 'Ô trống', ChoGuiXe: 'Chỗ gửi xe', DaGanHo: 'Đã gán hộ' };
    const STATUS_MARK = { Trong: '', ChoGuiXe: 'P', DaGanHo: 'H' };

    const slotById = (id) => state.zone?.slots.find((s) => s.id === Number(id)) ?? null;
    const effectiveStatus = (slot) => state.pending.get(slot.id) ?? slot.status;

    const paintCellView = (slot) => {
        const node = state.cells.get(slot.id);
        if (!node) return;
        const status = effectiveStatus(slot);
        const pending = state.pending.has(slot.id);
        const selected = state.assignSlot?.id === slot.id;
        node.className = `pk-cell pk-cell-${status}${pending ? ' pk-pending' : ''}${selected ? ' pk-selected' : ''}`;
        node.dataset.status = status;
        node.textContent = STATUS_MARK[status] ?? '';
        const owner = slot.householdNumber && !pending ? ` · hộ ${slot.householdNumber}` : '';
        const tip = `${slot.code} · ${STATUS_LABEL[status] ?? status}${owner}${pending ? ' · chưa lưu' : ''}`;
        node.title = tip;
        node.setAttribute('aria-label', tip);
    };

    const applyZoom = () => {
        const slider = el('pkZoom');
        const grid = el('pkGrid');
        if (!slider || !grid) return;
        const size = Math.min(MAX_CELL, Math.max(MIN_CELL, Number(slider.value) || MIN_CELL));
        grid.style.setProperty('--cell-size', `${size}px`);
    };

    // Chỉ BQT ở chế độ tô mới chặn cuộn cảm ứng trên lưới
    const updatePaintable = () => {
        el('pkGrid')?.classList.toggle('pk-paintable', canEdit() && state.mode !== 'assign');
    };

    const renderGrid = () => {
        const grid = el('pkGrid');
        state.cells = new Map();
        const cells = (state.zone?.slots ?? []).map((slot) => {
            const node = document.createElement('button');
            node.type = 'button';
            node.dataset.slotId = String(slot.id);
            state.cells.set(slot.id, node);
            paintCellView(slot);
            return node;
        });
        grid.replaceChildren(...cells);
        grid.style.setProperty('--pk-cols', String(state.zone?.cols ?? 1));
        applyZoom();
        updatePaintable();
    };

    const renderPending = () => {
        const count = state.pending.size;
        const label = el('pkPendingCount');
        if (!label) return;
        label.textContent = count ? `${count} ô chưa lưu` : 'Chưa có thay đổi';
        el('pkSave').disabled = count === 0 || state.saving;
        el('pkDiscard').disabled = count === 0 || state.saving;
    };

    const paint = (node) => {
        const slot = slotById(node.dataset.slotId);
        if (!slot) return;
        if (slot.status === 'DaGanHo') {
            showAlert(`Chỗ ${slot.code} đã gán cho hộ, hãy bỏ gán trước khi đổi.`);
            return;
        }
        if (slot.status === state.mode) state.pending.delete(slot.id);
        else state.pending.set(slot.id, state.mode);
        paintCellView(slot);
        renderPending();
    };

    const closeAssign = () => {
        const previous = state.assignSlot;
        state.assignSlot = null;
        const form = el('pkAssignForm');
        if (form) form.hidden = true;
        if (previous) paintCellView(previous);
    };

    const openAssign = (slot) => {
        hideAlert();
        if (state.pending.has(slot.id)) return showAlert('Hãy lưu hoặc hủy thay đổi của ô này trước khi gán hộ.');
        if (slot.status === 'Trong') return showAlert(`Ô ${slot.code} chưa được đánh dấu là chỗ gửi xe.`);
        closeAssign();
        state.assignSlot = slot;
        paintCellView(slot);
        const form = el('pkAssignForm');
        form.hidden = false;
        el('pkAssignTarget').textContent = slot.householdNumber
            ? `Chỗ ${slot.code} đang gán cho hộ ${slot.householdNumber}.`
            : `Gán chỗ ${slot.code} cho hộ:`;
        fill(el('pkAssignHousehold'),
            state.households.map((h) => option(h.householdId, householdText(h))),
            slot.householdId ?? state.households[0]?.householdId);
        el('pkUnassign').hidden = slot.status !== 'DaGanHo';
    };

    const assign = async (householdId) => {
        const slot = state.assignSlot;
        if (!slot) return;
        const gen = generation;
        const result = await api(`${API}/o/${slot.id}/ho`, { method: 'PUT', body: { householdId } });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không gán được chỗ đỗ.');

        Object.assign(slot, result.data);
        closeAssign();
        paintCellView(slot);
        showAlert(householdId === null
            ? `Đã bỏ gán chỗ ${slot.code}.`
            : `Đã gán chỗ ${slot.code} cho hộ ${slot.householdNumber}.`, true);
    };

    const save = async () => {
        if (!state.zone || state.pending.size === 0 || state.saving) return;
        hideAlert();
        const zoneId = state.zone.id;
        const gen = generation;
        const groups = new Map();
        for (const [id, status] of state.pending) {
            if (!groups.has(status)) groups.set(status, []);
            groups.get(status).push(id);
        }

        state.saving = true;
        renderPending();
        let saved = 0;
        for (const [status, slotIds] of groups) {
            const result = await api(`${API}/khu/${zoneId}/o`, { method: 'PUT', body: { slotIds, status } });
            if (gen !== generation || !root()) return;
            if (!result.ok) {
                // Giữ lại phần chưa lưu để người dùng sửa rồi lưu tiếp
                state.saving = false;
                renderPending();
                return failure(result, 'Không lưu được thay đổi.');
            }
            saved += slotIds.length;
            for (const id of slotIds) {
                const slot = slotById(id);
                if (slot) slot.status = status;
                state.pending.delete(id);
                if (slot) paintCellView(slot);
            }
        }
        state.saving = false;
        renderPending();
        showAlert(`Đã lưu ${saved} ô.`, true);
    };

    const discard = () => {
        const changed = [...state.pending.keys()];
        state.pending.clear();
        changed.forEach((id) => { const slot = slotById(id); if (slot) paintCellView(slot); });
        renderPending();
    };

    const setMode = (mode) => {
        state.mode = mode;
        root().querySelectorAll('[data-pk-mode]').forEach((b) => {
            const active = b.dataset.pkMode === mode;
            b.classList.toggle('is-active', active);
            b.setAttribute('aria-pressed', String(active));
        });
        if (mode !== 'assign') closeAssign();
        updatePaintable();
    };

    const selectZone = async (zoneId) => {
        const gen = generation;
        const result = await api(`${API}/khu/${zoneId}`);
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tải được bãi gửi xe.');
        state.zone = result.data;
        state.pending.clear();
        closeAssign();
        el('pkZoneSelect').value = String(zoneId);
        renderGrid();
        renderPending();
    };

    const renderZones = () => {
        const has = state.zones.length > 0;
        el('pkZonesEmpty').hidden = has;
        el('pkZoneArea').hidden = !has;
        fill(el('pkZoneSelect'), state.zones.map((z) => option(z.id, `${z.code} – ${z.name}`)), state.zone?.id ?? state.zones[0]?.id);
    };

    // ===== Hộ, loại xe, phương tiện =====

    const householdText = (h) => h.memberCount === 0
        ? `${h.householdNumber} (không có cư dân)`
        : `${h.householdNumber} – còn ${Math.max(0, h.limit - h.activeVehicles)}/${h.limit} xe`;

    const typeById = (id) => state.types.find((t) => t.id === Number(id)) ?? null;

    const renderHouseholdOptions = () => {
        const filter = el('pkFilterHousehold');
        fill(filter, [option('', 'Tất cả hộ'), ...state.households.map((h) => option(h.householdId, h.householdNumber))], filter.value);

        const form = el('pkVehicleForm');
        if (!form) return;
        const select = field(form, 'householdId');
        const selected = state.editing ? state.editing.householdId : select.value;
        fill(select, [
            option('', 'Chọn hộ'),
            // Hộ đủ xe bị khóa; khi sửa thì giữ nguyên hộ của xe
            ...state.households.map((h) => option(h.householdId, householdText(h), h.activeVehicles >= h.limit))
        ], selected);
        select.disabled = state.editing !== null;
    };

    const renderTypeOptions = () => {
        const form = el('pkVehicleForm');
        if (!form) return;
        const select = field(form, 'vehicleTypeId');
        const current = state.editing?.vehicleTypeId ?? select.value;
        const usable = state.types.filter((t) => t.isActive || t.id === Number(current));
        fill(select, [option('', 'Chọn loại xe'), ...usable.map((t) => option(t.id, t.name))], current);
        applyPlateRule();
    };

    const applyPlateRule = () => {
        const form = el('pkVehicleForm');
        if (!form) return;
        const type = typeById(field(form, 'vehicleTypeId').value);
        const plate = field(form, 'plate');
        plate.required = type?.requiresPlate === true;
        plate.placeholder = type && !type.requiresPlate ? 'Không bắt buộc' : 'vd 29A-123.45';
    };

    const loadSlotOptions = async (householdId, selected = '') => {
        const form = el('pkVehicleForm');
        if (!form) return;
        const select = field(form, 'slotId');
        const none = () => option('', 'Không chọn chỗ');
        fill(select, [none()], '');
        if (!householdId) return;

        const gen = generation;
        const result = await api(`${API}/o?hoGiaDinh=${encodeURIComponent(householdId)}`);
        // Người dùng có thể đã đổi hộ trong lúc chờ
        if (gen !== generation || !root() || String(field(form, 'householdId').value) !== String(householdId)) return;
        if (!result.ok) return failure(result, 'Không tải được chỗ đỗ của hộ.');
        const free = result.data.filter((s) => s.vehicleId === null || s.vehicleId === state.editing?.id);
        fill(select, [none(), ...free.map((s) => option(s.slotId, s.code))], selected);
    };

    const renderVehicles = () => {
        const rows = state.vehicles.map((v) => {
            const tr = document.createElement('tr');
            const buttons = canEdit() && v.isActive
                ? [button('Sửa', { pkEdit: String(v.id) }), button('Ngừng gửi', { pkStop: String(v.id) })]
                : [];
            tr.append(
                cell(v.plate ?? '—'),
                cell(v.vehicleTypeName),
                cell(v.householdNumber),
                cell(v.slotCode ?? '—'),
                actionsCell([badge(v.isActive ? 'Đang gửi' : 'Đã ngừng', v.isActive ? 'badge-ok' : 'badge-muted')]),
                actionsCell(buttons));
            return tr;
        });
        el('pkVehicleRows').replaceChildren(...rows);
        el('pkVehiclesEmpty').hidden = state.vehicles.length > 0;
    };

    const renderTypes = () => {
        const body = el('pkTypeRows');
        if (!body) return;
        body.replaceChildren(...state.types.map((t) => {
            const tr = document.createElement('tr');
            tr.append(
                cell(t.name),
                cell(t.requiresPlate ? 'Cần biển' : 'Không cần'),
                actionsCell([badge(t.isActive ? 'Đang dùng' : 'Ngừng dùng', t.isActive ? 'badge-ok' : 'badge-muted')]),
                actionsCell([button(t.isActive ? 'Ngừng dùng' : 'Dùng lại', { pkTypeToggle: String(t.id) })]));
            return tr;
        }));
    };

    const vehicleQuery = () => {
        const form = el('pkSearchForm');
        const params = new URLSearchParams();
        const household = field(form, 'householdId').value;
        const plate = field(form, 'plate').value.trim();
        if (household) params.set('hoGiaDinh', household);
        if (plate) params.set('bienSo', plate);
        const query = params.toString();
        return query ? `${API}/xe?${query}` : `${API}/xe`;
    };

    const loadVehicles = async () => {
        const gen = generation;
        const result = await api(vehicleQuery());
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tải được danh sách phương tiện.');
        state.vehicles = result.data;
        renderVehicles();
    };

    // Sau khi thêm, sửa, ngừng xe: số xe của hộ và danh sách đổi
    const reloadVehicleData = async () => {
        const gen = generation;
        const households = await api(`${API}/ho`);
        if (gen !== generation || !root()) return;
        if (households.ok) {
            state.households = households.data;
            renderHouseholdOptions();
        }
        await loadVehicles();
    };

    const resetVehicleForm = () => {
        const form = el('pkVehicleForm');
        if (!form) return;
        state.editing = null;
        form.reset();
        field(form, 'householdId').disabled = false;
        el('pkVehicleFormTitle').textContent = 'Đăng ký xe';
        el('pkVehicleSubmit').textContent = 'Đăng ký';
        el('pkVehicleCancel').hidden = true;
        renderHouseholdOptions();
        renderTypeOptions();
        fill(field(form, 'slotId'), [option('', 'Không chọn chỗ')], '');
    };

    const startEdit = async (vehicleId) => {
        const vehicle = state.vehicles.find((v) => v.id === Number(vehicleId));
        const form = el('pkVehicleForm');
        if (!vehicle || !form) return;
        hideAlert();
        state.editing = vehicle;
        el('pkVehicleFormTitle').textContent = `Sửa xe ${vehicle.plate ?? vehicle.vehicleTypeName}`;
        el('pkVehicleSubmit').textContent = 'Lưu';
        el('pkVehicleCancel').hidden = false;
        renderHouseholdOptions();
        renderTypeOptions();
        field(form, 'plate').value = vehicle.plate ?? '';
        await loadSlotOptions(vehicle.householdId, vehicle.slotId ?? '');
    };

    const submitVehicle = async (form) => {
        hideAlert();
        const editing = state.editing;
        const common = {
            vehicleTypeId: Number(field(form, 'vehicleTypeId').value) || null,
            plate: field(form, 'plate').value.trim() || null,
            slotId: Number(field(form, 'slotId').value) || null
        };
        const request = editing
            ? { url: `${API}/xe/${editing.id}`, method: 'PUT', body: common }
            : {
                url: `${API}/xe`, method: 'POST',
                body: { householdId: Number(field(form, 'householdId').value) || null, ...common }
            };

        const gen = generation;
        const result = await api(request.url, request);
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không lưu được phương tiện.');
        showAlert(editing ? 'Đã cập nhật phương tiện.' : 'Đã đăng ký xe.', true);
        resetVehicleForm();
        await reloadVehicleData();
    };

    const stopVehicle = async (vehicleId) => {
        const vehicle = state.vehicles.find((v) => v.id === Number(vehicleId));
        if (!vehicle) return;
        if (!window.confirm(`Ngừng gửi xe ${vehicle.plate ?? vehicle.vehicleTypeName} của hộ ${vehicle.householdNumber}?`)) return;
        hideAlert();
        const gen = generation;
        const result = await api(`${API}/xe/${vehicle.id}/ngung`, { method: 'POST' });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không ngừng gửi được xe.');
        showAlert('Đã ngừng gửi xe.', true);
        if (state.editing?.id === vehicle.id) resetVehicleForm();
        await reloadVehicleData();
    };

    const reloadTypes = async () => {
        const gen = generation;
        const result = await api(`${API}/loai-xe`);
        if (gen !== generation || !root() || !result.ok) return;
        state.types = result.data;
        renderTypes();
        renderTypeOptions();
        renderFees();
    };

    const toggleType = async (typeId) => {
        const type = typeById(typeId);
        if (!type) return;
        hideAlert();
        const gen = generation;
        const result = await api(`${API}/loai-xe/${type.id}`, {
            method: 'PUT',
            body: { name: type.name, requiresPlate: type.requiresPlate, isActive: !type.isActive }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không cập nhật được loại xe.');
        await reloadTypes();
    };

    const submitType = async (form) => {
        hideAlert();
        const gen = generation;
        const result = await api(`${API}/loai-xe`, {
            method: 'POST',
            body: { name: field(form, 'name').value.trim(), requiresPlate: Boolean(field(form, 'requiresPlate').checked) }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không thêm được loại xe.');
        form.reset();
        showAlert('Đã thêm loại xe.', true);
        await reloadTypes();
    };

    const submitZone = async (form) => {
        hideAlert();
        const gen = generation;
        const result = await api(`${API}/khu`, {
            method: 'POST',
            body: {
                code: field(form, 'code').value.trim(),
                name: field(form, 'name').value.trim(),
                rows: Number(field(form, 'rows').value),
                cols: Number(field(form, 'cols').value),
                note: field(form, 'note').value.trim() || null
            }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tạo được bãi gửi xe.');
        form.reset();
        state.zones.push({ id: result.data.id, code: result.data.code, name: result.data.name });
        state.zone = result.data;
        renderZones();
        showAlert(`Đã tạo bãi ${result.data.code}.`, true);
        await selectZone(result.data.id);
    };

    // ===== Phí gửi xe =====

    const pad = (value) => String(value).padStart(2, '0');
    const isoDay = (date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
    const todayIso = () => isoDay(new Date());
    const tomorrowIso = () => {
        const date = new Date();
        date.setDate(date.getDate() + 1);
        return isoDay(date);
    };
    const money = (value) => Number(value).toLocaleString('vi-VN');
    const dayText = (iso) => iso.split('-').reverse().join('/');

    const currentRate = (fee) => {
        const today = todayIso();
        return fee.rates.find((r) => r.effectiveFrom <= today && (!r.effectiveTo || r.effectiveTo > today)) ?? null;
    };
    // Giá đã đặt cho ngày sau, gần nhất trước
    const nextRate = (fee) => {
        const today = todayIso();
        return fee.rates
            .filter((r) => r.effectiveFrom > today)
            .sort((a, b) => a.effectiveFrom.localeCompare(b.effectiveFrom))[0] ?? null;
    };

    const renderFees = () => {
        const body = el('pkFeeRows');
        if (!body || state.fees === null) return;
        body.replaceChildren(...state.types.map((type) => {
            const fee = state.fees.find((f) => f.vehicleTypeId === type.id) ?? null;
            const current = fee ? currentRate(fee) : null;
            const next = fee ? nextRate(fee) : null;
            let price = current ? money(current.rate) : '—';
            if (next) price += ` (từ ${dayText(next.effectiveFrom)}: ${money(next.rate)})`;

            const buttons = [];
            if (canEdit() && fee) buttons.push(button('Đổi đơn giá', { pkFeeRate: String(fee.id) }));
            else if (canEdit() && type.isActive) buttons.push(button('Tạo khoản thu', { pkFeeCreate: String(type.id) }));

            const tr = document.createElement('tr');
            tr.append(
                cell(type.name),
                actionsCell([badge(type.isActive ? 'Đang dùng' : 'Ngừng dùng', type.isActive ? 'badge-ok' : 'badge-muted')]),
                cell(fee ? `${fee.code} – ${fee.name}` : 'Chưa có khoản thu'),
                cell(price),
                cell(current ? dayText(current.effectiveFrom) : '—'),
                actionsCell(buttons));
            return tr;
        }));
    };

    const loadFees = async () => {
        const gen = generation;
        const result = await api(FEE_API);
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tải được khoản thu gửi xe.');
        state.fees = result.data.filter((f) => f.calculationBasis === 'PhuongTien');
        renderFees();
    };

    const closeFeeForms = () => {
        state.feeType = null;
        state.feeItem = null;
        for (const id of ['pkFeeCreateForm', 'pkFeeRateForm']) {
            const form = el(id);
            if (form) form.hidden = true;
        }
    };

    const openFeeCreate = (typeId) => {
        const type = typeById(typeId);
        const form = el('pkFeeCreateForm');
        if (!type || !form) return;
        hideAlert();
        closeFeeForms();
        state.feeType = type;
        form.reset();
        form.hidden = false;
        el('pkFeeCreateTitle').textContent = `Tạo khoản thu gửi xe cho ${type.name}`;
        field(form, 'code').value = `GUIXE_${type.id}`;
        field(form, 'name').value = `Phí gửi ${type.name.toLocaleLowerCase('vi')}`;
        const from = field(form, 'effectiveFrom');
        from.value = todayIso();
        from.min = todayIso();
    };

    const openFeeRate = (feeId) => {
        const fee = state.fees?.find((f) => f.id === Number(feeId));
        const form = el('pkFeeRateForm');
        if (!fee || !form) return;
        hideAlert();
        closeFeeForms();
        state.feeItem = fee;
        form.reset();
        form.hidden = false;
        el('pkFeeRateTitle').textContent = `Đổi đơn giá ${fee.code} – ${fee.name}`;
        // Giá mới phải bắt đầu sau giá đang có, nên gợi ý từ ngày mai
        const from = field(form, 'effectiveFrom');
        from.value = tomorrowIso();
        from.min = todayIso();
    };

    const submitFeeCreate = async (form) => {
        const type = state.feeType;
        if (!type) return;
        hideAlert();
        const gen = generation;
        const result = await api(FEE_API, {
            method: 'POST',
            body: {
                code: field(form, 'code').value.trim(),
                name: field(form, 'name').value.trim(),
                feeType: 'BatBuoc',
                feeScope: 'Chung',
                feeCycle: 'Thang',
                calculationBasis: 'PhuongTien',
                vehicleTypeId: type.id,
                unit: 'xe',
                rate: Number(field(form, 'rate').value),
                effectiveFrom: field(form, 'effectiveFrom').value
            }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tạo được khoản thu gửi xe.');
        closeFeeForms();
        showAlert(`Đã tạo khoản thu gửi xe cho ${type.name}.`, true);
        await loadFees();
    };

    const submitFeeRate = async (form) => {
        const fee = state.feeItem;
        if (!fee) return;
        hideAlert();
        const gen = generation;
        const result = await api(`${FEE_API}/${fee.id}/don-gia`, {
            method: 'POST',
            body: {
                rateMode: 'Chung',
                rate: Number(field(form, 'rate').value),
                effectiveFrom: field(form, 'effectiveFrom').value
            }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không đổi được đơn giá.');
        closeFeeForms();
        showAlert(`Đã đổi đơn giá ${fee.code}.`, true);
        await loadFees();
    };

    // ===== Nạp trang =====

    const load = async () => {
        if (!root()) return;
        const gen = ++generation;
        state = freshState();
        hideAlert();

        const [zones, types, households, vehicles] = await Promise.all(
            [API, `${API}/loai-xe`, `${API}/ho`, `${API}/xe`].map((url) => api(url)));
        // Người dùng có thể đã chuyển sang trang khác trong lúc chờ API
        if (gen !== generation || !root()) return;
        const results = [zones, types, households, vehicles];
        if (results.some((r) => r.status === 401)) return;
        const failed = results.find((r) => !r.ok);
        if (failed) return failure(failed, 'Không tải được dữ liệu gửi xe.');

        state.zones = zones.data;
        state.types = types.data;
        state.households = households.data;
        state.vehicles = vehicles.data;

        renderZones();
        renderHouseholdOptions();
        renderTypeOptions();
        renderTypes();
        renderVehicles();
        renderFees();
        if (state.zones.length) await selectZone(state.zones[0].id);
    };

    // ===== Sự kiện (gắn một lần) =====

    document.addEventListener('click', (event) => {
        const target = event.target;
        if (!root() || !target.closest) return;

        const tab = target.closest('[data-pk-tab]');
        if (tab) return switchTab(tab.dataset.pkTab);

        const mode = target.closest('[data-pk-mode]');
        if (mode) return setMode(mode.dataset.pkMode);

        const slotCell = target.closest('[data-slot-id]');
        if (slotCell) {
            const slot = slotById(slotCell.dataset.slotId);
            if (slot && canEdit() && state.mode === 'assign') openAssign(slot);
            return;
        }

        if (target.closest('#pkSave')) return save();
        if (target.closest('#pkDiscard')) return discard();
        if (target.closest('#pkUnassign')) return assign(null);
        if (target.closest('#pkAssignClose')) return closeAssign();
        if (target.closest('#pkVehicleCancel')) return resetVehicleForm();
        if (target.closest('#pkFeeCreateCancel') || target.closest('#pkFeeRateCancel')) return closeFeeForms();
        const createFee = target.closest('[data-pk-fee-create]');
        if (createFee) return openFeeCreate(createFee.dataset.pkFeeCreate);
        const changeRate = target.closest('[data-pk-fee-rate]');
        if (changeRate) return openFeeRate(changeRate.dataset.pkFeeRate);
        if (target.closest('#pkSearchClear')) {
            el('pkSearchForm').reset();
            return loadVehicles();
        }

        const edit = target.closest('[data-pk-edit]');
        if (edit) return startEdit(edit.dataset.pkEdit);
        const stop = target.closest('[data-pk-stop]');
        if (stop) return stopVehicle(stop.dataset.pkStop);
        const toggle = target.closest('[data-pk-type-toggle]');
        if (toggle) return toggleType(toggle.dataset.pkTypeToggle);
    });

    document.addEventListener('submit', (event) => {
        const form = event.target;
        if (!root()) return;
        const handler = {
            pkZoneForm: submitZone,
            pkVehicleForm: submitVehicle,
            pkTypeForm: submitType,
            pkFeeCreateForm: submitFeeCreate,
            pkFeeRateForm: submitFeeRate,
            pkSearchForm: loadVehicles,
            pkAssignForm: (f) => assign(Number(field(f, 'householdId').value))
        }[form.id];
        if (!handler) return;
        event.preventDefault();
        return handler(form);
    });

    document.addEventListener('change', (event) => {
        const target = event.target;
        if (!root()) return;

        if (target.id === 'pkZoneSelect') {
            if (state.pending.size && !window.confirm('Có thay đổi chưa lưu. Bỏ qua và đổi bãi?')) {
                target.value = String(state.zone.id);
                return;
            }
            return selectZone(Number(target.value));
        }
        const form = target.closest?.('#pkVehicleForm');
        if (!form) return;
        if (target === field(form, 'householdId')) return loadSlotOptions(target.value);
        if (target === field(form, 'vehicleTypeId')) return applyPlateRule();
    });

    document.addEventListener('input', (event) => {
        if (root() && event.target.id === 'pkZoom') applyZoom();
    });

    // Tô ô: bấm (chuột trái hoặc chạm) rồi kéo. Tìm ô theo tọa độ nên chuột và cảm ứng dùng chung một đường.
    document.addEventListener('pointerdown', (event) => {
        if (!root() || !canEdit() || state.mode === 'assign' || event.button !== 0) return;
        const node = event.target.closest?.('[data-slot-id]');
        if (!node) return;
        event.preventDefault();
        hideAlert();
        state.painting = true;
        paint(node);
    });

    document.addEventListener('pointermove', (event) => {
        if (!state.painting || !root()) return;
        const node = document.elementFromPoint(event.clientX, event.clientY)?.closest?.('[data-slot-id]');
        if (node) paint(node);
    });

    const stopPainting = () => { state.painting = false; };
    document.addEventListener('pointerup', stopPainting);
    document.addEventListener('pointercancel', stopPainting);

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
