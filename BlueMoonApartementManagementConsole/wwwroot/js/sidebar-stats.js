// Số liệu "Chung cư đang quản lý" ở sidebar: gọi API thay vì truy vấn DbContext trong layout.
(() => {
    const load = async () => {
        const target = document.getElementById('sidebarBuildingStats');
        if (!target) return;

        try {
            const res = await fetch('/api/tong-quan/thong-ke', {
                credentials: 'same-origin',
                headers: { 'Accept': 'application/json' }
            });
            if (res.status === 401) return;
            if (!res.ok) return;

            const data = await res.json();
            target.textContent = `${data.buildingCount} tòa nhà · ${data.apartmentCount} căn hộ`;
        } catch {
            // Lỗi mạng: giữ nguyên nội dung cũ (rỗng ở lần tải đầu)
        }
    };

    load();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', load);
})();
