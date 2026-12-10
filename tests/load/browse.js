import http from 'k6/http';
import { check, sleep } from 'k6';

// Load test thủ công cho NFR-006 (≥ 50 phiên đồng thời). KHÔNG chạy trong CI:
// cần môi trường demo/test có tài khoản và dữ liệu thật, chạy trước release (G8).
//
// Chạy:
//   k6 run -e BASE_URL=http://localhost:5105 -e USERNAME=<tài khoản> -e PASSWORD=<mật khẩu> tests/load/browse.js
// Cảnh báo: mỗi VU tạo một phiên đăng nhập thật và ghi nhật ký vào database đích.
// Chỉ chạy trên database test/demo, không chạy trên dữ liệu thật.

export const options = {
    scenarios: {
        fifty_sessions: {
            executor: 'constant-vus',
            vus: Number(__ENV.VUS || 50),
            duration: __ENV.DURATION || '2m',
        },
    },
    thresholds: {
        http_req_failed: ['rate<0.01'],
        http_req_duration: ['p(95)<1500'],
    },
};

const BASE = __ENV.BASE_URL || 'http://localhost:5105';
const USERNAME = __ENV.USERNAME;
const PASSWORD = __ENV.PASSWORD;

// Chỉ lấy các input hidden của form đăng nhập (trang /login có cả form đăng ký).
function loginFormFields(html) {
    const forms = html.match(/<form[^>]*>[\s\S]*?<\/form>/g) || [];
    const loginForm = forms.find((form) => form.includes('value="login"'));
    const fields = {};
    if (!loginForm) return fields;

    const re = /<input[^>]*type="hidden"[^>]*>/g;
    let tag;
    while ((tag = re.exec(loginForm)) !== null) {
        const name = /name="([^"]+)"/.exec(tag[0]);
        const value = /value="([^"]*)"/.exec(tag[0]);
        if (name) fields[name[1]] = value ? value[1] : '';
    }
    return fields;
}

export default function () {
    if (!USERNAME || !PASSWORD) throw new Error('Thiếu -e USERNAME hoặc -e PASSWORD');

    const loginPage = http.get(`${BASE}/login`);
    const form = loginFormFields(loginPage.body);
    form['Input.Username'] = USERNAME;
    form['Input.Password'] = PASSWORD;

    const login = http.post(`${BASE}/login`, form, { redirects: 5 });
    check(login, {
        'đăng nhập thành công': (r) => r.status === 200 && !r.url.endsWith('/login'),
    });

    check(http.get(`${BASE}/`), { 'trang chủ 200': (r) => r.status === 200 });
    check(http.get(`${BASE}/can-ho/ho-so`), { 'hồ sơ căn hộ 200': (r) => r.status === 200 });

    sleep(1);
}
