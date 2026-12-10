// Trang chủ: tải số liệu từ GET /api/trang-chu rồi điền vào khung và vẽ biểu đồ thu phí 6 tháng.
(() => {
    const el = (id) => document.getElementById(id);
    const dashboard = () => el('welcomeDashboard');
    let payload = null;

    const formatMillion = (value) =>
        Number(value / 1_000_000).toLocaleString('vi-VN', {
            minimumFractionDigits: 1,
            maximumFractionDigits: 1
        }) + ' triệu đ';

    const formatCurrency = (value) => Number(value).toLocaleString('vi-VN') + ' đ';

    const setText = (id, text) => {
        const node = el(id);
        if (node) node.textContent = text;
    };

    const drawChart = () => {
        const canvas = el('welcomeIncomeChart');
        const empty = el('welcomeChartEmpty');
        const chart = payload?.chart;
        const labels = Array.isArray(chart?.labels) ? chart.labels : [];
        const paid = Array.isArray(chart?.paid) ? chart.paid : [];
        const unpaid = Array.isArray(chart?.unpaid) ? chart.unpaid : [];
        const hasData = [...paid, ...unpaid].some((value) => Number(value) > 0);

        if (empty) empty.hidden = hasData;
        if (!canvas || !hasData || !window.BlueMoonCharts || typeof window.Chart === 'undefined') return;

        const config = window.BlueMoonCharts.stackedBar(labels, paid, unpaid, {
            paidLabel: 'Đã thu',
            unpaidLabel: 'Còn phải thu',
            unit: 'triệu đ'
        });
        window.BlueMoonCharts.draw('welcomeIncomeChart', config);
    };

    const renderActivities = () => {
        const list = el('welcomeActivities');
        if (!list) return;

        list.replaceChildren();
        const activities = Array.isArray(payload?.recentActivities) ? payload.recentActivities : [];
        if (activities.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'activity-empty';
            empty.textContent = 'Chưa có hoạt động nào được ghi nhận.';
            list.append(empty);
            return;
        }

        activities.forEach((activity) => {
            const item = document.createElement('article');
            item.className = 'activity-item';

            const icon = document.createElement('span');
            icon.className = 'activity-icon';
            icon.setAttribute('aria-hidden', 'true');
            const glyph = document.createElement('span');
            glyph.className = 'icon';
            glyph.style.setProperty('--icon', `url('${activity.icon}')`);
            icon.append(glyph);

            const body = document.createElement('div');
            body.className = 'activity-body';
            const title = document.createElement('span');
            title.className = 'activity-title';
            title.textContent = activity.title;
            const meta = document.createElement('span');
            meta.className = 'activity-meta';
            meta.textContent = activity.meta;
            body.append(title, meta);

            item.append(icon, body);
            list.append(item);
        });
    };

    const render = () => {
        if (!payload) return;

        setText('welcomeOccupied', `${payload.occupiedApartments} / ${payload.totalApartments}`);
        setText('welcomeOccupancyRate', `${payload.occupancyRate}% tỷ lệ lấp đầy`);
        setText('welcomeResidentCount', String(payload.residentCount));
        setText('welcomeHouseholdCount', `${payload.householdCount} hộ gia đình`);
        setText('welcomeCollected', formatMillion(payload.collectedAmount));

        const rateNote = el('welcomePlanRateNote');
        if (rateNote) {
            rateNote.textContent = `${payload.planRate}% kế hoạch thu`;
            rateNote.className = 'stat-note ' + (payload.planRate >= 100 ? 'is-success' : 'is-warning');
        }

        setText('welcomePlanLabel', payload.activePeriodLabel
            ? `Kế hoạch tháng ${payload.activePeriodLabel}`
            : 'Kế hoạch tháng');
        setText('welcomePlanValue', formatMillion(payload.planAmount));

        const progress = el('welcomePlanProgress');
        if (progress) progress.setAttribute('aria-valuenow', String(payload.planRate));
        const bar = el('welcomePlanProgressBar');
        if (bar) bar.style.width = `${payload.planRate}%`;

        setText('welcomePaidHouseholds', `${payload.paidHouseholds} / ${payload.totalHouseholds}`);
        setText('welcomePlanRate', `${payload.planRate}%`);
        setText('welcomeRemaining', formatCurrency(payload.remainingAmount));

        renderActivities();
        drawChart();
    };

    const load = async () => {
        if (!dashboard()) return;

        try {
            const res = await fetch('/api/trang-chu', {
                credentials: 'same-origin',
                headers: { 'Accept': 'application/json' }
            });
            if (res.status === 401) {
                location.assign('/login');
                return;
            }
            if (!res.ok) return;

            payload = await res.json();
            render();
        } catch {
            // Lỗi mạng: giữ khung "–"
        }
    };

    window.addEventListener('bluemoon:themechange', drawChart);
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
    load();
})();
