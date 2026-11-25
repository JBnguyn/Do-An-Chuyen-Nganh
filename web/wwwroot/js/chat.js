// ===== H AUTO - khung chat trợ lý =====
// Tin nhắn lưu trên server (bảng ConversationMessages): tải lại trang vẫn còn,
// nhân viên trả lời ở trang Hộp thư thì khung chat tự lấy về (hỏi server vài giây một lần).
(function () {
    var root = document.querySelector('[data-chat]');
    if (!root) return;

    var panel = root.querySelector('[data-chat-panel]');
    var body = root.querySelector('[data-chat-body]');
    var form = root.querySelector('[data-chat-form]');
    var input = root.querySelector('[data-chat-text]');
    var suggest = root.querySelector('[data-chat-suggest]');
    var status = root.querySelector('[data-chat-status]');
    var badge = root.querySelector('[data-chat-badge]');
    var token = root.querySelector('input[name="__RequestVerificationToken"]').value;
    var urls = {
        ask: root.dataset.askUrl,
        image: root.dataset.imageUrl,
        history: root.dataset.historyUrl,
        poll: root.dataset.pollUrl,
        reset: root.dataset.resetUrl
    };
    var fileInput = root.querySelector('[data-chat-file]');
    var money = new Intl.NumberFormat('vi-VN');

    var messages = [];     // [{id, sender, content, products, img, staffName, at}]
    var mode = 'bot';      // 'bot' | 'human'
    var loaded = false;
    var busy = false;
    var pending = null;    // tin khách vừa gửi, chưa có id (hiện ngay cho mượt)
    var unread = 0;
    var pollTimer = null;

    var WELCOME = 'Xin chào! Mình là trợ lý của H AUTO. Bạn cần tìm phụ tùng gì, cho dòng xe nào? ' +
        'Ưng món nào thì nhắn "lấy cái này" là mình lên đơn luôn trong chat nha.';

    function esc(s) {
        return String(s || '').replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    function productHtml(p) {
        var img = p.imageUrl ? '<img src="' + esc(p.imageUrl) + '" alt="" />' : '<i class="bi bi-box-seam"></i>';
        var stock = p.stock <= 0 ? '<span class="text-secondary">Hết hàng</span>'
            : p.stock <= 5 ? '<span class="text-warning">Còn ' + p.stock + '</span>'
            : '<span class="text-success">Còn hàng</span>';
        return '<a class="chat-product" href="' + esc(p.url) + '">' +
            '<span class="chat-product-img">' + img + '</span>' +
            '<span class="flex-grow-1"><b>' + esc(p.name) + '</b>' +
            '<small>Mã ' + esc(p.partNumber) + ' · ' + stock + '</small></span>' +
            '<span class="chat-product-price">' + money.format(p.price) + ' ₫</span></a>';
    }

    function bubble(m) {
        if (m.sender === 'system') {
            return '<div class="chat-system"><span>' + esc(m.content) + '</span></div>';
        }
        var me = m.sender === 'user';
        var html = '<div class="chat-msg ' + (me ? 'me' : 'bot') + (m.sender === 'staff' ? ' staff' : '') + '">';
        if (m.sender === 'staff') html += '<span class="chat-staff-name"><i class="bi bi-person-badge"></i> ' + esc(m.staffName || 'Nhân viên') + '</span>';
        if (m.img) html += '<img class="chat-img" src="' + esc(m.img) + '" alt="Ảnh đã gửi" />';
        var text = m.img ? String(m.content || '').replace(/^\[Ảnh\]\s*/, '') : m.content;
        if (text) html += '<div class="chat-bubble">' + esc(text).replace(/\n/g, '<br>') + '</div>';
        if (m.products && m.products.length) {
            html += '<div class="chat-products">' + m.products.map(productHtml).join('') + '</div>';
        }
        return html + '</div>';
    }

    // ----- Vạch ngăn ngày giữa các tin nhắn (theo giờ Việt Nam) -----
    var dayFmt = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' });

    function dayKey(ms) {
        var d = new Date(ms);
        return ms && !isNaN(d.getTime()) ? dayFmt.format(d) : '';
    }

    function dayLabel(key) {
        var today = dayKey(Date.now());
        if (key === today) return 'Hôm nay';
        if (key === dayKey(Date.now() - 86400000)) return 'Hôm qua';
        var p = key.split('-');
        return p[0] === today.slice(0, 4) ? p[2] + '/' + p[1] : p[2] + '/' + p[1] + '/' + p[0];
    }

    function thread() {
        var prev = '';
        var list = pending ? messages.concat([pending]) : messages;
        return list.map(function (m) {
            var key = dayKey(m.at);
            var sep = key && key !== prev ? '<div class="chat-day"><span>' + dayLabel(key) + '</span></div>' : '';
            if (key) prev = key;
            return sep + bubble(m);
        }).join('');
    }

    function render() {
        body.innerHTML = bubble({ sender: 'bot', content: WELCOME }) + thread() +
            (busy ? '<div class="chat-msg bot"><div class="chat-bubble chat-typing"><span></span><span></span><span></span></div></div>' : '');
        suggest.hidden = messages.length > 0 || !!pending;
        if (status) {
            status.textContent = mode === 'human' ? 'Nhân viên đang hỗ trợ bạn' : 'Tư vấn phụ tùng, giá và đặt hàng';
        }
        root.classList.toggle('human', mode === 'human');
        body.scrollTop = body.scrollHeight;
    }

    function setBadge(n) {
        unread = n;
        if (!badge) return;
        badge.hidden = n <= 0;
        badge.textContent = n > 9 ? '9+' : String(n);
    }

    /** Ghép tin mới từ server vào danh sách (bỏ tin đã có). Trả về số tin mới không phải của khách. */
    function merge(data) {
        if (data.mode) mode = data.mode;
        var known = {};
        messages.forEach(function (m) { known[m.id] = true; });
        var fresh = 0;
        (data.messages || []).forEach(function (m) {
            if (known[m.id]) return;
            messages.push(m);
            if (m.sender !== 'user') fresh++;
        });
        messages.sort(function (a, b) { return a.id - b.id; });
        return fresh;
    }

    function lastId() {
        return messages.length ? messages[messages.length - 1].id : 0;
    }

    function getJson(url) {
        return fetch(url, { headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); });
    }

    function loadHistory() {
        return getJson(urls.history).then(function (data) {
            messages = [];
            merge(data);
            loaded = true;
            render();
        }).catch(function () { loaded = true; render(); });
    }

    function poll() {
        if (busy || !loaded) return;
        getJson(urls.poll + '?after=' + lastId()).then(function (data) {
            var fresh = merge(data);
            if (fresh > 0) {
                if (panel.hidden) setBadge(unread + fresh);
                else render();
            } else if (!panel.hidden && data.mode) {
                render();
            }
        }).catch(function () { /* mất mạng thì thử lại lần sau */ });
    }

    function schedulePoll() {
        clearInterval(pollTimer);
        // Mở khung chat: 4 giây hỏi một lần; đóng: 20 giây (chỉ để hiện số tin mới)
        pollTimer = setInterval(poll, panel.hidden ? 20000 : 4000);
    }

    function send(text) {
        text = (text || '').trim();
        if (!text || busy) return;
        pending = { id: 0, at: Date.now(), sender: 'user', content: text };
        busy = mode !== 'human'; // chế độ nhân viên: không hiện "đang soạn tin" của bot
        render();

        fetch(urls.ask, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token },
            body: JSON.stringify({ message: text })
        })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (data) { pending = null; merge(data); })
            .catch(function () {
                pending = null;
                messages.push({ id: lastId() + 0.5, at: Date.now(), sender: 'bot', content: 'Xin lỗi, hiện mình chưa trả lời được. Bạn thử lại sau ít phút nhé.' });
            })
            .finally(function () {
                busy = false;
                render();
                input.focus();
            });
    }

    // ----- Gửi ảnh: thu nhỏ trên trình duyệt rồi gửi lên server -----
    function resize(file, maxSize, quality) {
        return new Promise(function (resolve, reject) {
            var img = new Image();
            var url = URL.createObjectURL(file);
            img.onload = function () {
                var scale = Math.min(1, maxSize / Math.max(img.width, img.height));
                var c = document.createElement('canvas');
                c.width = Math.round(img.width * scale);
                c.height = Math.round(img.height * scale);
                c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
                URL.revokeObjectURL(url);
                c.toBlob(function (blob) {
                    resolve({ blob: blob, dataUrl: c.toDataURL('image/jpeg', 0.6) });
                }, 'image/jpeg', quality);
            };
            img.onerror = function () { URL.revokeObjectURL(url); reject(); };
            img.src = url;
        });
    }

    function sendImage(file) {
        if (!file || busy) return;
        var note = input.value.trim();
        input.value = '';
        busy = true;

        Promise.all([resize(file, 1280, 0.85), resize(file, 240, 0.6)])
            .then(function (r) {
                pending = { id: 0, at: Date.now(), sender: 'user', content: note, img: r[1].dataUrl };
                render();
                var fd = new FormData();
                fd.append('image', r[0].blob, 'photo.jpg');
                fd.append('message', note);
                fd.append('thumb', r[1].dataUrl);
                return fetch(urls.image, { method: 'POST', headers: { 'RequestVerificationToken': token }, body: fd });
            })
            .then(function (res) {
                return res.json().then(function (data) {
                    if (!res.ok) throw new Error(data && data.error);
                    return data;
                });
            })
            .then(function (data) { pending = null; merge(data); })
            .catch(function (err) {
                pending = null;
                messages.push({
                    id: lastId() + 0.5, at: Date.now(), sender: 'bot',
                    content: (err && err.message && isNaN(err.message)) ? err.message
                        : 'Xin lỗi, mình chưa gửi được ảnh này. Bạn thử ảnh khác hoặc gõ tên phụ tùng giúp mình nha.'
                });
            })
            .finally(function () {
                busy = false;
                fileInput.value = '';
                render();
            });
    }

    function reset() {
        if (busy) return;
        fetch(urls.reset, { method: 'POST', headers: { 'RequestVerificationToken': token } })
            .then(function (r) { return r.json(); })
            .then(function (data) { messages = []; mode = 'bot'; merge(data); render(); })
            .catch(function () { /* bỏ qua */ });
    }

    fileInput.addEventListener('change', function () {
        if (fileInput.files && fileInput.files[0]) sendImage(fileInput.files[0]);
    });

    function toggle(open) {
        var show = typeof open === 'boolean' ? open : panel.hidden;
        panel.hidden = !show;
        root.classList.toggle('open', show);
        if (show) {
            setBadge(0);
            if (!loaded) loadHistory(); else { render(); poll(); }
            input.focus();
        }
        schedulePoll();
    }

    root.addEventListener('click', function (e) {
        if (e.target.closest('[data-chat-toggle]')) toggle();
        else if (e.target.closest('[data-chat-reset]')) reset();
        else if (e.target.closest('[data-chat-photo]')) fileInput.click();
        else if (e.target.closest('[data-chat-quick]')) send(e.target.closest('[data-chat-quick]').textContent);
    });
    form.addEventListener('submit', function (e) {
        e.preventDefault();
        var text = input.value;
        input.value = '';
        send(text);
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && !panel.hidden) toggle(false);
    });

    // Tải lịch sử ngay (để biết có tin mới của nhân viên khi khung chat còn đóng)
    loadHistory().then(function () {
        var lastSeen = 0;
        try { lastSeen = Number(localStorage.getItem('3hauto-chat-seen')) || 0; } catch (e) { /* bỏ qua */ }
        var n = messages.filter(function (m) { return m.sender === 'staff' && m.id > lastSeen; }).length;
        if (panel.hidden) setBadge(n);
    });
    schedulePoll();

    // Nhớ tin cuối đã xem để không báo lại tin cũ
    setInterval(function () {
        if (!panel.hidden && messages.length) {
            try { localStorage.setItem('3hauto-chat-seen', String(lastId())); } catch (e) { /* bỏ qua */ }
        }
    }, 3000);

    // ===== Nút "Chat qua Zalo" =====
    // Điện thoại: link https://zalo.me/... tự mở app Zalo.
    // Máy tính: link zalo.me mở trên trình duyệt bắt đăng nhập Zalo Web bằng mã QR, nên mở thẳng app Zalo PC
    // bằng link zalo://zalo.me/... (Zalo PC đăng ký sẵn kiểu link này khi cài). Máy chưa cài Zalo PC
    // thì hiện thêm link "Mở bằng Zalo Web" để khách tự chọn (không tự mở, tránh mở trùng khi trình duyệt đang hỏi).
    // Cũng dùng cho nút "Mở Zalo" ở trang Xe của tôi (data-zalo-open).
    var zaloWeb = root.querySelector('[data-chat-zalo-web]');
    document.querySelectorAll('[data-chat-zalo], [data-zalo-open]').forEach(function (zaloLink) {
        zaloLink.addEventListener('click', function (e) {
            var mobile = /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent);
            var web = zaloLink.href;
            if (mobile || !/^https:\/\/([a-z0-9-]+\.)*zalo\.me\//i.test(web)) return; // để trình duyệt mở link như thường

            e.preventDefault();
            window.location.href = web.replace(/^https:\/\//i, 'zalo://');
            if (zaloWeb && zaloLink.hasAttribute('data-chat-zalo')) zaloWeb.hidden = false;
        });
    });
})();
