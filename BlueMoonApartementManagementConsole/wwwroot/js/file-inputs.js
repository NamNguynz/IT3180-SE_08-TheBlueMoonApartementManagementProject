// Nâng cấp mọi ô chọn tệp: liệt kê tệp đã chọn, xem ảnh/PDF trong hộp thoại (không mở tab mới), xóa từng tệp.
(() => {
    const LIST_CLASS = 'file-picks';
    let dialog = null;
    let image = null;
    let frame = null;
    let nameEl = null;
    let objectUrl = null;

    const revoke = () => {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = null;
    };

    const ensureDialog = () => {
        if (dialog) return;
        dialog = document.createElement('dialog');
        dialog.className = 'file-preview-dialog';
        dialog.setAttribute('aria-label', 'Xem trước tệp');

        const head = document.createElement('div');
        head.className = 'file-preview-head';
        nameEl = document.createElement('span');
        nameEl.className = 'file-preview-name';
        const close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn-link';
        close.dataset.fileClose = '';
        close.setAttribute('aria-label', 'Đóng');
        close.textContent = '✕';
        head.append(nameEl, close);

        image = document.createElement('img');
        image.id = 'filePreviewImage';
        image.alt = 'Ảnh xem trước';
        image.hidden = true;

        frame = document.createElement('iframe');
        frame.id = 'filePreviewFrame';
        frame.title = 'Xem trước tệp';
        frame.hidden = true;

        dialog.append(head, image, frame);
        dialog.addEventListener('close', revoke);
        dialog.addEventListener('click', (event) => {
            // Bấm ra ngoài nội dung (vùng nền của dialog) thì đóng.
            if (event.target === dialog) dialog.close();
        });
        document.body.append(dialog);
    };

    const preview = (file) => {
        ensureDialog();
        revoke();
        objectUrl = URL.createObjectURL(file);
        nameEl.textContent = file.name;
        const isImage = (file.type || '').startsWith('image/');
        image.hidden = !isImage;
        frame.hidden = isImage;
        if (isImage) image.src = objectUrl;
        else frame.src = objectUrl;
        dialog.showModal();
    };

    const listFor = (input) => {
        const next = input.nextElementSibling;
        if (next && next.classList.contains(LIST_CLASS)) return next;
        const list = document.createElement('div');
        list.className = LIST_CLASS;
        input.insertAdjacentElement('afterend', list);
        return list;
    };

    const removeFile = (input, index) => {
        if (input.multiple && typeof DataTransfer !== 'undefined') {
            const transfer = new DataTransfer();
            [...input.files].forEach((file, i) => {
                if (i !== index) transfer.items.add(file);
            });
            input.files = transfer.files;
        } else {
            input.value = '';
        }
        render(input);
    };

    const render = (input) => {
        const files = [...(input.files ?? [])];
        const list = listFor(input);
        list.replaceChildren(...files.map((file, index) => {
            const row = document.createElement('div');
            row.className = 'file-pick';
            const name = document.createElement('span');
            name.className = 'file-pick-name';
            name.textContent = file.name;

            const view = document.createElement('button');
            view.type = 'button';
            view.className = 'btn-link';
            view.textContent = 'Xem';
            view.addEventListener('click', () => preview(file));

            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'btn-link';
            remove.textContent = 'Xóa';
            remove.addEventListener('click', () => removeFile(input, index));

            row.append(name, view, remove);
            return row;
        }));
    };

    const init = () => {
        document.querySelectorAll('input[type="file"]').forEach(render);
    };

    document.addEventListener('change', (event) => {
        if (event.target?.type === 'file') render(event.target);
    });
    document.addEventListener('click', (event) => {
        if (event.target.closest?.('[data-file-close]')) dialog?.close();
    });

    init();
    if (window.Blazor?.addEventListener) window.Blazor.addEventListener('enhancedload', init);
})();
