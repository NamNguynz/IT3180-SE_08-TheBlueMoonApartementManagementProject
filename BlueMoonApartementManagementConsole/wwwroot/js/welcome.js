// Trang chủ: vẽ biểu đồ thu phí 6 tháng bằng dữ liệu Razor truyền qua data-chart.
(() => {
    const dataEl = document.getElementById('welcomeChartData');
    const canvas = document.getElementById('welcomeIncomeChart');
    if (!dataEl || !canvas) return;

    let payload;
    try {
        payload = JSON.parse(dataEl.dataset.chart || '{}');
    } catch {
        payload = {};
    }

    const labels = Array.isArray(payload.labels) ? payload.labels : [];
    const paid = Array.isArray(payload.paid) ? payload.paid : [];
    const unpaid = Array.isArray(payload.unpaid) ? payload.unpaid : [];
    const hasData = [...paid, ...unpaid].some((value) => Number(value) > 0);
    const empty = document.getElementById('welcomeChartEmpty');

    const draw = () => {
        if (empty) empty.hidden = hasData;
        if (!hasData || !window.BlueMoonCharts || typeof window.Chart === 'undefined') return;
        const config = window.BlueMoonCharts.stackedBar(labels, paid, unpaid, {
            paidLabel: 'Đã thu',
            unpaidLabel: 'Còn phải thu',
            unit: 'triệu đ'
        });
        window.BlueMoonCharts.draw('welcomeIncomeChart', config);
    };

    draw();
    window.addEventListener('bluemoon:themechange', draw);
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', draw);
})();
