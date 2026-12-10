// Gắn token chống CSRF vào mọi lệnh fetch ghi dữ liệu (POST/PUT/PATCH/DELETE).
// Token do DashboardLayout render vào #csrfToken; đọc lại mỗi lần vì enhanced navigation có thể thay phần tử.
(() => {
    const token = () => document.getElementById('csrfToken')?.dataset.token;
    const originalFetch = window.fetch;

    window.fetch = (input, init = {}) => {
        const method = (init.method || (input instanceof Request ? input.method : 'GET')).toUpperCase();
        if (!['GET', 'HEAD', 'OPTIONS'].includes(method)) {
            const value = token();
            if (value) {
                init.headers = new Headers(init.headers || {});
                init.headers.set('RequestVerificationToken', value);
            }
        }
        return originalFetch(input, init);
    };
})();
