// Chuyển về trang đăng nhập nhưng giữ trang đang dở để quay lại sau khi đăng nhập (H3).
window.redirectToLogin = () => {
    const returnUrl = location.pathname + location.search;
    location.assign('/login?ReturnUrl=' + encodeURIComponent(returnUrl));
};
