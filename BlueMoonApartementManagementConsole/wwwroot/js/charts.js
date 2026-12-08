// Tiện ích Chart.js dùng chung cho các trang báo cáo.
// Màu lấy từ token CSS của theme đang bật để biểu đồ đổi theo Modern/Vivid.
(() => {
    if (window.BlueMoonCharts) return;

    const registry = new Map();

    const token = (name, fallback) => {
        const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
        return value || fallback;
    };

    const ink = () => token('--text', '#1f2937');
    const muted = () => token('--muted', '#6b7280');
    const grid = () => token('--border', '#e5e7eb');
    const primary = () => token('--primary', '#3f6096');
    const chartPaid = () => token('--chart-paid', primary());
    const chartUnpaid = () => token('--chart-unpaid', '#bbdace');

    const palette = () => {
        const accent = token('--accent', '#9dbbeb');
        return [primary(), accent, '#c48a63', '#5f9c86', '#b06a8a', '#8b8fc0', '#b8a25e', '#6fa6a1'];
    };

    const currency = (value) => `${Number(value ?? 0).toLocaleString('vi-VN')} đ`;

    const base = () => ({
        responsive: true,
        maintainAspectRatio: false,
        animation: { duration: 320 },
        plugins: {
            legend: {
                position: 'bottom',
                labels: { color: ink(), usePointStyle: true, boxWidth: 9, padding: 14 }
            },
            tooltip: {
                callbacks: {
                    label: (ctx) => {
                        const raw = ctx.parsed?.y ?? ctx.parsed?.x ?? ctx.parsed ?? 0;
                        return ` ${ctx.label ?? ''}: ${currency(raw)}`.replace(/^ : /, ' ');
                    }
                }
            }
        },
        scales: {
            x: {
                ticks: { color: muted(), maxRotation: 0, autoSkip: true },
                grid: { display: false },
                border: { color: grid() }
            },
            y: {
                beginAtZero: true,
                ticks: {
                    color: muted(),
                    callback: (value) => Number(value).toLocaleString('vi-VN')
                },
                grid: { color: grid() },
                border: { display: false }
            }
        }
    });

    const bar = (labels, data, label, color) => ({
        type: 'bar',
        data: {
            labels,
            datasets: [{
                label,
                data,
                backgroundColor: color || primary(),
                borderRadius: 6,
                maxBarThickness: 44
            }]
        },
        options: base()
    });

    const stackedBar = (labels, paid, unpaid, options = {}) => {
        const config = base();
        const paidLabel = options.paidLabel || 'Đã thu';
        const unpaidLabel = options.unpaidLabel || 'Còn phải thu';
        const unit = options.unit || 'triệu đ';

        config.plugins.tooltip.callbacks.label = (ctx) =>
            ` ${ctx.dataset.label}: ${Number(ctx.parsed?.y ?? 0).toLocaleString('vi-VN')} ${unit}`;
        config.scales.x.stacked = true;
        config.scales.y.stacked = true;
        config.scales.y.ticks.callback = (value) => `${Number(value).toLocaleString('vi-VN')} tr`;

        return {
            type: 'bar',
            data: {
                labels,
                datasets: [
                    {
                        label: paidLabel,
                        data: paid,
                        backgroundColor: chartPaid(),
                        borderRadius: 6,
                        maxBarThickness: 34,
                        stack: 'income'
                    },
                    {
                        label: unpaidLabel,
                        data: unpaid,
                        backgroundColor: chartUnpaid(),
                        borderRadius: 6,
                        maxBarThickness: 34,
                        stack: 'income'
                    }
                ]
            },
            options: config
        };
    };

    const lines = (labels, data, label, color) => {
        const config = base();
        const stroke = color || primary();
        return {
            type: 'line',
            data: {
                labels,
                datasets: [{
                    label,
                    data,
                    borderColor: stroke,
                    backgroundColor: `${stroke}26`,
                    fill: true,
                    tension: 0.32,
                    pointRadius: 3,
                    pointBackgroundColor: stroke
                }]
            },
            options: config
        };
    };

    const doughnut = (labels, data, colors) => {
        const config = base();
        delete config.scales;
        config.cutout = '62%';
        return {
            type: 'doughnut',
            data: {
                labels,
                datasets: [{
                    data,
                    backgroundColor: colors || palette(),
                    borderWidth: 0,
                    hoverOffset: 4
                }]
            },
            options: config
        };
    };

    const draw = (id, config) => {
        const canvas = document.getElementById(id);
        if (!canvas || typeof window.Chart === 'undefined') return null;
        const existing = registry.get(id);
        if (existing) existing.destroy();
        const chart = new window.Chart(canvas, config);
        registry.set(id, chart);
        return chart;
    };

    const destroy = (id) => {
        const chart = registry.get(id);
        if (!chart) return;
        chart.destroy();
        registry.delete(id);
    };

    window.BlueMoonCharts = {
        token, ink, muted, grid, primary, chartPaid, chartUnpaid,
        palette, currency, base, bar, stackedBar, lines, doughnut, draw, destroy
    };
})();
