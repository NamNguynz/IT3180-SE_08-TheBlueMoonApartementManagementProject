// Trang Điện nước (/dich-vu/dien-nuoc, PBI-040): nhà cung cấp, đơn giá của khoản thu hộ, giá riêng của căn hộ, tra giá.
// Script nạp một lần ở App.razor; sự kiện gắn một lần vào document, dữ liệu nạp lại mỗi lần Blazor chuyển trang.
// Phần chỉnh sửa chỉ có trong HTML của BQT (QuanTriHeThong); Kế toán chỉ xem và tra giá.
// Đơn giá nằm ở khoản thu của module Billing nên trang đọc và ghi qua /api/khoan-thu.
(() => {
    const API = '/api/dien-nuoc';
    const FEE_API = '/api/khoan-thu';
    const HOUSEHOLD_API = '/api/ky-thu/ho-gia-dinh';

    const TYPE_LABEL = { Dien: 'Điện', Nuoc: 'Nước', Internet: 'Internet' };
    const DEFAULT_UNIT = { Dien: 'kWh', Nuoc: 'm³', Internet: 'gói' };
    const FEE_PREFIX = { Dien: 'DIEN', Nuoc: 'NUOC', Internet: 'NET' };
    const FEE_NAME = { Dien: 'Tiền điện', Nuoc: 'Tiền nước', Internet: 'Tiền internet' };
    const APARTMENT_TYPES = [['CanHo', 'Căn hộ ở'], ['Kiot', 'Kiot'], ['Penthouse', 'Penthouse']];
    const KIND_LABEL = { Chung: 'Giá chung', TheoLoai: 'Theo loại căn hộ', BacThang: 'Bậc thang' };
    const SOURCE_LABEL = { GiaRieng: 'Giá riêng của căn hộ', ...KIND_LABEL };

    const el = (id) => document.getElementById(id);
    const root = () => el('utilityPage');
    const canEdit = () => el('utProviderForm') !== null;

    // Số lần nạp trang: kết quả của lần nạp cũ (đã chuyển trang) bị bỏ
    let generation = 0;
    let state = freshState();

    function freshState() {
        return {
            providers: [], fees: [], households: null,
            editingProvider: null, feeForm: null, ownStop: null, tierRows: []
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
        const box = el('utAlert');
        if (!box) return;
        box.className = success ? 'alert alert-success' : 'alert';
        box.textContent = message;
        box.hidden = false;
    };
    const hideAlert = () => {
        const box = el('utAlert');
        if (box) box.hidden = true;
    };
    const failure = (result, fallback) => showAlert(result.data?.message ?? fallback);

    // ===== Phần tử và định dạng dùng chung =====

    const option = (value, text) => {
        const node = document.createElement('option');
        node.value = String(value);
        node.textContent = text;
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
    const paragraph = (text) => {
        const node = document.createElement('p');
        node.textContent = text;
        return node;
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

    const pad = (value) => String(value).padStart(2, '0');
    const isoDay = (date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
    const todayIso = () => isoDay(new Date());
    const tomorrowIso = () => {
        const date = new Date();
        date.setDate(date.getDate() + 1);
        return isoDay(date);
    };
    const dayText = (iso) => iso.split('-').reverse().join('/');
    const money = (value) => Number(value).toLocaleString('vi-VN');
    const num = (value) => Number(value).toLocaleString('vi-VN', { maximumFractionDigits: 2 });

    // ===== Chuyển tab =====

    const switchTab = (tabId) => {
        const page = root();
        if (!page) return;
        page.querySelectorAll('[data-ut-tab]').forEach((tab) => {
            const active = tab.dataset.utTab === tabId;
            tab.classList.toggle('is-active', active);
            tab.setAttribute('aria-selected', String(active));
        });
        page.querySelectorAll('.tab-panel').forEach((panel) => {
            panel.classList.toggle('is-active', panel.id === tabId);
        });
        // Danh sách căn hộ chỉ cần khi xem đơn giá
        if (tabId === 'utTabRates') return ensureHouseholds();
    };

    // ===== Nhà cung cấp =====

    const providerById = (id) => state.providers.find((p) => p.id === Number(id)) ?? null;

    const renderProviders = () => {
        const rows = state.providers.map((p) => {
            const tr = document.createElement('tr');
            const buttons = canEdit()
                ? [button('Sửa', { utProviderEdit: String(p.id) }),
                    button(p.isActive ? 'Ngừng' : 'Dùng lại', { utProviderToggle: String(p.id) })]
                : [];
            tr.append(
                cell(p.name),
                cell(TYPE_LABEL[p.serviceType] ?? p.serviceType),
                cell(p.unit),
                cell(p.phone ?? '—'),
                cell(p.bankAccount ?? '—'),
                actionsCell([badge(p.isActive ? 'Đang dùng' : 'Ngừng dùng', p.isActive ? 'badge-ok' : 'badge-muted')]),
                actionsCell(buttons));
            return tr;
        });
        el('utProviderRows').replaceChildren(...rows);
        el('utProvidersEmpty').hidden = state.providers.length > 0;
    };

    const resetProviderForm = () => {
        const form = el('utProviderForm');
        if (!form) return;
        state.editingProvider = null;
        form.reset();
        const type = field(form, 'serviceType');
        type.disabled = false;
        if (!type.value) type.value = 'Dien';
        field(form, 'unit').value = DEFAULT_UNIT[type.value] ?? '';
        el('utProviderFormTitle').textContent = 'Thêm nhà cung cấp';
        el('utProviderSubmit').textContent = 'Thêm nhà cung cấp';
        el('utProviderCancel').hidden = true;
    };

    const startEditProvider = (id) => {
        const provider = providerById(id);
        const form = el('utProviderForm');
        if (!provider || !form) return;
        hideAlert();
        state.editingProvider = provider;
        field(form, 'name').value = provider.name;
        field(form, 'serviceType').value = provider.serviceType;
        field(form, 'serviceType').disabled = true; // loại dịch vụ không đổi được sau khi tạo
        field(form, 'unit').value = provider.unit;
        field(form, 'phone').value = provider.phone ?? '';
        field(form, 'bankAccount').value = provider.bankAccount ?? '';
        el('utProviderFormTitle').textContent = `Sửa nhà cung cấp ${provider.name}`;
        el('utProviderSubmit').textContent = 'Lưu';
        el('utProviderCancel').hidden = false;
    };

    const submitProvider = async (form) => {
        hideAlert();
        const editing = state.editingProvider;
        const common = {
            name: field(form, 'name').value.trim(),
            unit: field(form, 'unit').value.trim(),
            phone: field(form, 'phone').value.trim() || null,
            bankAccount: field(form, 'bankAccount').value.trim() || null
        };
        const gen = generation;
        const result = editing
            ? await api(`${API}/${editing.id}`, { method: 'PUT', body: { ...common, isActive: editing.isActive } })
            : await api(API, { method: 'POST', body: { ...common, serviceType: field(form, 'serviceType').value } });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không lưu được nhà cung cấp.');
        resetProviderForm();
        showAlert(editing ? 'Đã cập nhật nhà cung cấp.' : 'Đã thêm nhà cung cấp.', true);
        await reloadData();
    };

    const toggleProvider = async (id) => {
        const provider = providerById(id);
        if (!provider) return;
        hideAlert();
        const gen = generation;
        const result = await api(`${API}/${provider.id}`, {
            method: 'PUT',
            body: {
                name: provider.name, phone: provider.phone, bankAccount: provider.bankAccount,
                unit: provider.unit, isActive: !provider.isActive
            }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không cập nhật được nhà cung cấp.');
        showAlert(provider.isActive ? 'Đã ngừng nhà cung cấp.' : 'Đã dùng lại nhà cung cấp.', true);
        await reloadData();
    };

    // Đổi loại dịch vụ thì gợi ý đơn vị, trừ khi người dùng đã tự nhập đơn vị khác
    const suggestUnit = (form) => {
        if (state.editingProvider) return;
        const unit = field(form, 'unit');
        if (!unit.value || Object.values(DEFAULT_UNIT).includes(unit.value))
            unit.value = DEFAULT_UNIT[field(form, 'serviceType').value] ?? '';
    };

    // ===== Bộ giá của khoản thu hộ =====

    const feeOfProvider = (providerId) => state.fees.find((f) => f.serviceProviderId === providerId) ?? null;
    const selectedProvider = () => providerById(el('utFeeProvider').value);
    const currentFee = () => {
        const provider = selectedProvider();
        return provider ? feeOfProvider(provider.id) : null;
    };

    const effectiveAt = (row, iso) => row.effectiveFrom <= iso && (!row.effectiveTo || row.effectiveTo > iso);
    const latestStart = (rows) => rows.reduce((max, r) => (r.effectiveFrom > max ? r.effectiveFrom : max), '');

    // Bộ giá có hiệu lực vào một ngày: cách bắt đầu sau cùng thắng (cùng quy tắc với máy chủ)
    const priceSetAt = (fee, iso) => {
        const candidates = [];
        const tiers = (fee.tierRates ?? []).filter((r) => effectiveAt(r, iso));
        if (tiers.length) {
            const from = latestStart(tiers);
            candidates.push({
                kind: 'BacThang', from,
                rows: tiers.filter((r) => r.effectiveFrom === from).sort((a, b) => a.fromQty - b.fromQty)
            });
        }
        const typed = (fee.typeRates ?? []).filter((r) => effectiveAt(r, iso));
        if (typed.length) {
            const from = latestStart(typed);
            candidates.push({ kind: 'TheoLoai', from, rows: typed.filter((r) => r.effectiveFrom === from) });
        }
        const common = (fee.rates ?? [])
            .filter((r) => effectiveAt(r, iso))
            .sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom))[0];
        if (common) candidates.push({ kind: 'Chung', from: common.effectiveFrom, rows: [common] });
        return candidates.sort((a, b) => b.from.localeCompare(a.from))[0] ?? null;
    };

    const nextStart = (fee, iso) => {
        const starts = [...(fee.rates ?? []), ...(fee.typeRates ?? []), ...(fee.tierRates ?? [])]
            .map((r) => r.effectiveFrom)
            .filter((from) => from > iso)
            .sort();
        return starts[0] ?? null;
    };

    const tierText = (tier) => (tier.toQty === null || tier.toQty === undefined
        ? `trên ${num(tier.fromQty)}: ${money(tier.rate)}`
        : `${num(tier.fromQty)}–${num(tier.toQty)}: ${money(tier.rate)}`);

    // Các con số của một bộ giá (không kèm nhãn cách tính)
    const valuesText = (kind, rows) => {
        if (kind === 'BacThang') return rows.map(tierText).join('; ');
        if (kind === 'TheoLoai') {
            return APARTMENT_TYPES
                .map(([type, label]) => {
                    const row = rows.find((r) => r.apartmentType === type);
                    return `${label} ${row ? money(row.rate) : '—'}`;
                })
                .join('; ');
        }
        return `${money(rows[0].rate)} đ`;
    };

    const describeSet = (set, unit) => (set.kind === 'Chung'
        ? `${KIND_LABEL.Chung}: ${valuesText('Chung', set.rows)} / ${unit}`
        : `${KIND_LABEL[set.kind]} (đ / ${unit}): ${valuesText(set.kind, set.rows)}`);

    const renderPrices = (fee) => {
        const today = todayIso();
        const lines = [];
        const current = priceSetAt(fee, today);
        lines.push(current
            ? `Đang áp dụng (từ ${dayText(current.from)}): ${describeSet(current, fee.unit)}`
            : 'Chưa có đơn giá hiệu lực hôm nay.');
        const next = nextStart(fee, today);
        const upcoming = next ? priceSetAt(fee, next) : null;
        if (upcoming) lines.push(`Sắp áp dụng từ ${dayText(next)}: ${describeSet(upcoming, fee.unit)}`);
        el('utFeePrices').replaceChildren(...lines.map(paragraph));
    };

    const groupByStart = (rows) => {
        const groups = new Map();
        for (const row of rows) {
            if (!groups.has(row.effectiveFrom)) groups.set(row.effectiveFrom, []);
            groups.get(row.effectiveFrom).push(row);
        }
        return [...groups.entries()].map(([from, group]) => ({ from, to: group[0].effectiveTo, rows: group }));
    };

    const renderHistory = (fee) => {
        const entries = [
            ...(fee.rates ?? []).map((r) => ({ kind: 'Chung', from: r.effectiveFrom, to: r.effectiveTo, rows: [r] })),
            ...groupByStart(fee.typeRates ?? []).map((g) => ({ kind: 'TheoLoai', ...g })),
            ...groupByStart(fee.tierRates ?? []).map((g) => ({
                kind: 'BacThang', ...g, rows: [...g.rows].sort((a, b) => a.fromQty - b.fromQty)
            }))
        ].sort((a, b) => b.from.localeCompare(a.from));
        el('utHistoryRows').replaceChildren(...entries.map((entry) => {
            const tr = document.createElement('tr');
            tr.append(
                cell(KIND_LABEL[entry.kind]),
                cell(valuesText(entry.kind, entry.rows)),
                cell(dayText(entry.from)),
                cell(entry.to ? dayText(entry.to) : '—'));
            return tr;
        }));
    };

    const renderOwnRates = (fee) => {
        const rows = [...(fee.apartmentRates ?? [])].sort((a, b) =>
            a.apartmentCode.localeCompare(b.apartmentCode) || b.effectiveFrom.localeCompare(a.effectiveFrom));
        // Chỉ giá mới nhất của mỗi căn, và còn hiệu lực, mới ngừng được
        const latest = new Map();
        for (const row of rows) {
            const known = latest.get(row.apartmentId);
            if (!known || row.effectiveFrom > known.effectiveFrom) latest.set(row.apartmentId, row);
        }
        const today = todayIso();
        el('utOwnRateRows').replaceChildren(...rows.map((row) => {
            const stoppable = canEdit() && latest.get(row.apartmentId) === row
                && (!row.effectiveTo || row.effectiveTo > today);
            const tr = document.createElement('tr');
            tr.append(
                cell(row.apartmentCode),
                cell(`${money(row.rate)} đ / ${fee.unit}`),
                cell(dayText(row.effectiveFrom)),
                cell(row.effectiveTo ? dayText(row.effectiveTo) : '—'),
                actionsCell(stoppable ? [button('Ngừng giá', { utOwnStop: String(row.apartmentId) })] : []));
            return tr;
        }));
        el('utOwnRatesEmpty').hidden = rows.length > 0;
    };

    const closeFeeForms = () => {
        state.feeForm = null;
        state.ownStop = null;
        for (const id of ['utFeeForm', 'utOwnStopForm']) {
            const form = el(id);
            if (form) form.hidden = true;
        }
        el('utLookupResult').hidden = true;
    };

    const renderFeePanel = () => {
        closeFeeForms();
        const provider = selectedProvider();
        const fee = provider ? feeOfProvider(provider.id) : null;
        el('utFeeNone').hidden = fee !== null;
        el('utFeeView').hidden = fee === null;
        const create = el('utFeeCreateOpen');
        if (create) create.hidden = !provider?.isActive;
        el('utFeeNoneText').textContent = provider && !provider.isActive
            ? 'Nhà cung cấp đã ngừng và chưa có khoản thu.'
            : 'Nhà cung cấp này chưa có khoản thu.';
        if (!fee) return;
        el('utFeeTitle').textContent = `${fee.code} – ${fee.name} (đơn vị: ${fee.unit})`;
        renderPrices(fee);
        renderHistory(fee);
        renderOwnRates(fee);
    };

    const renderRates = () => {
        const none = state.providers.length === 0;
        el('utRatesEmpty').hidden = !none;
        el('utRatesArea').hidden = none;
        if (none) return;
        const select = el('utFeeProvider');
        fill(select,
            state.providers.map((p) =>
                option(p.id, `${p.name} (${TYPE_LABEL[p.serviceType] ?? p.serviceType})${p.isActive ? '' : ' – ngừng'}`)),
            select.value || state.providers[0].id);
        renderFeePanel();
    };

    // ===== Danh sách căn hộ (nạp khi mở tab Đơn giá) =====

    const fillApartmentSelects = () => {
        const options = [option('', 'Chọn căn hộ'),
            ...(state.households ?? []).map((h) => option(h.apartmentId, `${h.apartmentCode} – hộ ${h.householdNumber}`))];
        for (const form of [el('utOwnRateForm'), el('utLookupForm')]) {
            if (form) fill(field(form, 'apartmentId'), options, '');
        }
    };

    const ensureHouseholds = async () => {
        if (state.households !== null) return;
        const gen = generation;
        const result = await api(HOUSEHOLD_API);
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không tải được danh sách căn hộ.');
        state.households = result.data;
        fillApartmentSelects();
    };

    // ===== Tạo khoản thu và đổi đơn giá (chỉ BQT) =====

    const tierRowsFor = () => state.tierRows;

    // Chỉ cập nhật chữ và trạng thái, không dựng lại ô nhập: gõ phím không được làm mất con trỏ
    const updateTierLabels = () => {
        const rows = tierRowsFor();
        rows.forEach((row, index) => {
            const last = index === rows.length - 1;
            row.from.textContent = `Từ ${index === 0 ? '0' : (rows[index - 1].to.value || '…')}`;
            row.to.disabled = last;
            if (last) row.to.value = '';
            row.to.placeholder = last ? 'Không giới hạn' : 'Đến';
        });
    };

    // Thêm hoặc bớt bậc thì dựng lại cả lưới
    const renderTierRows = () => {
        updateTierLabels();
        el('utTierRows').replaceChildren(...tierRowsFor().flatMap((row) => [row.from, row.to, row.rate]));
    };

    const addTierRow = () => {
        const from = document.createElement('span');
        const to = document.createElement('input');
        to.type = 'number';
        to.min = '0';
        to.step = 'any';
        to.dataset.utTierTo = '1';
        const rate = document.createElement('input');
        rate.type = 'number';
        rate.min = '1';
        rate.step = 'any';
        rate.placeholder = 'Đơn giá (đ)';
        tierRowsFor().push({ from, to, rate });
        renderTierRows();
    };

    const removeTierRow = () => {
        if (tierRowsFor().length <= 1) return;
        tierRowsFor().pop();
        renderTierRows();
    };

    const resetTiers = () => {
        state.tierRows = [];
        addTierRow();
        addTierRow();
    };

    const applyMode = () => {
        const form = el('utFeeForm');
        if (!form) return;
        const mode = field(form, 'mode').value;
        el('utCommonBlock').hidden = mode !== 'Chung';
        el('utTypedBlock').hidden = mode !== 'TheoLoai';
        el('utTierBlock').hidden = mode !== 'BacThang';
    };

    const openFeeForm = (mode) => {
        const provider = selectedProvider();
        const form = el('utFeeForm');
        if (!provider || !form) return;
        const fee = feeOfProvider(provider.id);
        if (mode === 'create' && (fee || !provider.isActive)) return;
        if (mode === 'change' && !fee) return;
        hideAlert();
        closeFeeForms();
        state.feeForm = { mode, provider, fee };
        form.reset();
        form.hidden = false;
        const creating = mode === 'create';
        el('utFeeFormTitle').textContent = creating
            ? `Tạo khoản thu cho ${provider.name}`
            : `Đổi đơn giá ${fee.code}`;
        el('utFeeSubmit').textContent = creating ? 'Tạo khoản thu' : 'Lưu đơn giá';
        el('utFeeCodeBlock').hidden = !creating;
        if (creating) {
            field(form, 'code').value = `${FEE_PREFIX[provider.serviceType]}_${provider.id}`;
            field(form, 'name').value = `${FEE_NAME[provider.serviceType]} – ${provider.name}`.slice(0, 100);
        }
        // Internet là gói cố định nên không có bậc thang
        const modes = [['Chung', 'Giá chung'], ['TheoLoai', 'Theo loại căn hộ']];
        if (provider.serviceType !== 'Internet') modes.push(['BacThang', 'Bậc thang']);
        fill(field(form, 'mode'), modes.map(([value, text]) => option(value, text)), 'Chung');
        const from = field(form, 'effectiveFrom');
        // Giá mới của khoản đã có phải bắt đầu sau giá hiện tại, nên gợi ý từ ngày mai
        from.value = creating ? todayIso() : tomorrowIso();
        from.min = todayIso();
        resetTiers();
        applyMode();
    };

    const tierProblem = () => {
        const rows = tierRowsFor();
        for (let i = 0; i < rows.length; i++) {
            const last = i === rows.length - 1;
            if (!last && rows[i].to.value === '') return `Bậc ${i + 1}: hãy nhập mức dùng đến.`;
            if (rows[i].rate.value === '') return `Bậc ${i + 1}: hãy nhập đơn giá.`;
        }
        return null;
    };

    const submitFee = async (form) => {
        const context = state.feeForm;
        if (!context) return;
        hideAlert();
        const { mode, provider, fee } = context;
        const rateMode = field(form, 'mode').value;
        const body = { rateMode, effectiveFrom: field(form, 'effectiveFrom').value };
        if (rateMode === 'Chung') {
            body.rate = Number(field(form, 'rate').value);
        } else if (rateMode === 'TheoLoai') {
            body.typeRates = APARTMENT_TYPES.map(([type]) => ({
                apartmentType: type, rate: Number(field(form, `rate_${type}`).value)
            }));
        } else {
            const problem = tierProblem();
            if (problem) return showAlert(problem);
            const rows = tierRowsFor();
            body.tiers = rows.map((row, index) => ({
                fromQty: index === 0 ? 0 : Number(rows[index - 1].to.value),
                toQty: index === rows.length - 1 ? null : Number(row.to.value),
                rate: Number(row.rate.value)
            }));
        }

        const gen = generation;
        const result = mode === 'create'
            ? await api(FEE_API, {
                method: 'POST',
                body: {
                    ...body,
                    code: field(form, 'code').value.trim(),
                    name: field(form, 'name').value.trim(),
                    feeType: 'ThuHo',
                    feeScope: 'Chung',
                    feeCycle: 'Thang',
                    calculationBasis: provider.serviceType === 'Internet' ? 'Ho' : 'ChiSo',
                    serviceProviderId: provider.id,
                    unit: provider.unit
                }
            })
            : await api(`${FEE_API}/${fee.id}/don-gia`, { method: 'POST', body });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, mode === 'create' ? 'Không tạo được khoản thu.' : 'Không đổi được đơn giá.');
        closeFeeForms();
        showAlert(mode === 'create' ? 'Đã tạo khoản thu.' : 'Đã đổi đơn giá.', true);
        await reloadData();
    };

    // ===== Giá riêng của căn hộ (chỉ BQT) =====

    const initOwnRateForm = () => {
        const form = el('utOwnRateForm');
        if (!form) return;
        form.reset();
        const from = field(form, 'effectiveFrom');
        from.value = todayIso();
        from.min = todayIso();
        fillApartmentSelects();
    };

    const submitOwnRate = async (form) => {
        const fee = currentFee();
        if (!fee) return;
        hideAlert();
        if (!field(form, 'apartmentId').value) return showAlert('Hãy chọn căn hộ cần đặt giá riêng.');
        const gen = generation;
        const result = await api(`${FEE_API}/${fee.id}/gia-rieng`, {
            method: 'POST',
            body: {
                apartmentId: Number(field(form, 'apartmentId').value),
                rate: Number(field(form, 'rate').value),
                effectiveFrom: field(form, 'effectiveFrom').value
            }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không đặt được giá riêng.');
        initOwnRateForm();
        showAlert('Đã đặt giá riêng cho căn hộ.', true);
        await reloadData();
    };

    const openOwnStop = (apartmentId) => {
        const fee = currentFee();
        const form = el('utOwnStopForm');
        if (!fee || !form) return;
        const row = (fee.apartmentRates ?? []).find((r) => r.apartmentId === Number(apartmentId));
        if (!row) return;
        hideAlert();
        state.ownStop = { apartmentId: row.apartmentId, code: row.apartmentCode };
        el('utOwnStopTarget').textContent = `Ngừng giá riêng của căn ${row.apartmentCode}: từ ngày đó căn quay về cách tính chung của khoản thu.`;
        const to = field(form, 'effectiveTo');
        to.value = tomorrowIso();
        to.min = todayIso();
        form.hidden = false;
    };

    const submitOwnStop = async (form) => {
        const fee = currentFee();
        const stop = state.ownStop;
        if (!fee || !stop) return;
        hideAlert();
        const gen = generation;
        const result = await api(`${FEE_API}/${fee.id}/gia-rieng/${stop.apartmentId}/ngung`, {
            method: 'POST',
            body: { effectiveTo: field(form, 'effectiveTo').value }
        });
        if (gen !== generation || !root()) return;
        if (!result.ok) return failure(result, 'Không ngừng được giá riêng.');
        closeFeeForms();
        showAlert(`Đã ngừng giá riêng của căn ${stop.code}.`, true);
        await reloadData();
    };

    // ===== Tra giá áp dụng =====

    const appliedText = (price, unit) => {
        const label = SOURCE_LABEL[price.source] ?? price.source;
        const head = `Căn ${price.apartmentCode} ngày ${dayText(price.date)}: ${label}`;
        if (price.source === 'BacThang') {
            return `${head} (đ / ${unit}): ${(price.tiers ?? []).map(tierText).join('; ')}`;
        }
        return `${head} ${money(price.rate)} đ / ${unit} (hiệu lực từ ${dayText(price.effectiveFrom)})`;
    };

    const submitLookup = async (form) => {
        const fee = currentFee();
        if (!fee) return;
        hideAlert();
        const apartmentId = field(form, 'apartmentId').value;
        const date = field(form, 'date').value;
        if (!apartmentId) return showAlert('Hãy chọn căn hộ cần tra giá.');
        const gen = generation;
        const result = await api(
            `${FEE_API}/${fee.id}/gia-ap-dung?canHo=${encodeURIComponent(apartmentId)}&ngay=${encodeURIComponent(date)}`);
        if (gen !== generation || !root()) return;
        const box = el('utLookupResult');
        if (!result.ok) {
            box.hidden = true;
            return failure(result, 'Không tra được giá.');
        }
        box.textContent = appliedText(result.data, fee.unit);
        box.hidden = false;
    };

    // ===== Nạp trang =====

    const reloadData = async () => {
        const gen = generation;
        const [providers, fees] = await Promise.all([api(API), api(FEE_API)]);
        if (gen !== generation || !root()) return;
        const failed = [providers, fees].find((r) => !r.ok && r.status !== 401);
        if (failed) return failure(failed, 'Không tải lại được dữ liệu điện nước.');
        if (!providers.ok || !fees.ok) return;
        state.providers = providers.data;
        state.fees = fees.data.filter((f) => f.feeType === 'ThuHo');
        renderProviders();
        renderRates();
    };

    const load = async () => {
        if (!root()) return;
        const gen = ++generation;
        state = freshState();
        hideAlert();

        const [providers, fees] = await Promise.all([api(API), api(FEE_API)]);
        // Người dùng có thể đã chuyển sang trang khác trong lúc chờ API
        if (gen !== generation || !root()) return;
        if (providers.status === 401 || fees.status === 401) return;
        const failed = [providers, fees].find((r) => !r.ok);
        if (failed) return failure(failed, 'Không tải được dữ liệu điện nước.');

        state.providers = providers.data;
        state.fees = fees.data.filter((f) => f.feeType === 'ThuHo');

        resetProviderForm();
        initOwnRateForm();
        const lookup = el('utLookupForm');
        field(lookup, 'date').value = todayIso();
        renderProviders();
        renderRates();
        // Chỉ số điện nước làm ở bước nhập chỉ số
        el('utReadingsEmpty').hidden = false;
    };

    // ===== Sự kiện (gắn một lần) =====

    document.addEventListener('click', (event) => {
        const target = event.target;
        if (!root() || !target.closest) return;

        const tab = target.closest('[data-ut-tab]');
        if (tab) return switchTab(tab.dataset.utTab);

        const edit = target.closest('[data-ut-provider-edit]');
        if (edit) return startEditProvider(edit.dataset.utProviderEdit);
        const toggle = target.closest('[data-ut-provider-toggle]');
        if (toggle) return toggleProvider(toggle.dataset.utProviderToggle);
        if (target.closest('#utProviderCancel')) return resetProviderForm();

        if (target.closest('#utFeeCreateOpen')) return openFeeForm('create');
        if (target.closest('#utFeeChangeOpen')) return openFeeForm('change');
        if (target.closest('#utFeeCancel')) return closeFeeForms();
        if (target.closest('#utTierAdd')) return addTierRow();
        if (target.closest('#utTierRemove')) return removeTierRow();

        const stop = target.closest('[data-ut-own-stop]');
        if (stop) return openOwnStop(stop.dataset.utOwnStop);
        if (target.closest('#utOwnStopCancel')) {
            state.ownStop = null;
            el('utOwnStopForm').hidden = true;
        }
    });

    document.addEventListener('submit', (event) => {
        const form = event.target;
        if (!root()) return;
        const handler = {
            utProviderForm: submitProvider,
            utFeeForm: submitFee,
            utOwnRateForm: submitOwnRate,
            utOwnStopForm: submitOwnStop,
            utLookupForm: submitLookup
        }[form.id];
        if (!handler) return;
        event.preventDefault();
        return handler(form);
    });

    document.addEventListener('change', (event) => {
        const target = event.target;
        if (!root() || !target.closest) return;
        if (target.id === 'utFeeProvider') return renderFeePanel();

        const providerForm = target.closest('#utProviderForm');
        if (providerForm && target === field(providerForm, 'serviceType')) return suggestUnit(providerForm);

        const feeForm = target.closest('#utFeeForm');
        if (feeForm && target === field(feeForm, 'mode')) return applyMode();
    });

    // Gõ mức "đến" của một bậc thì nhãn "Từ" của bậc kế tiếp đổi theo
    document.addEventListener('input', (event) => {
        if (root() && event.target.dataset?.utTierTo !== undefined) updateTierLabels();
    });

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
