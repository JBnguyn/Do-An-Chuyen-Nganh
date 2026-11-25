// ===== Hộp thư nhân viên: xem và trả lời một cuộc trò chuyện =====
// Hỏi server 3 giây một lần để lấy tin mới của khách / bot.
(function () {
    var root = document.querySelector('[data-inbox]');
    if (!root) return;

    var thread = root.querySelector('[data-inbox-thread]');
    var form = root.querySelector('[data-inbox-form]');
    var text = root.querySelector('[data-inbox-text]');
    var modeBadge = document.querySelector('[data-inbox-mode]');
    var tokenInput = form ? form.querySelector('input[name="__RequestVerificationToken"]') : null;
    var money = new Intl.NumberFormat('vi-VN');
    var timeFmt = new Intl.DateTimeFormat('vi-VN', { hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit' });

    var messages = [];
    var sending = false;

    function esc(s) {
        return String(s || '').replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    var who = { user: 'Khách', bot: 'Bot', staff: 'Nhân viên' };

    function row(m) {
        if (m.sender === 'system') return '<div class="inbox-system"><span>' + esc(m.content) + '</span></div>';
        var side = m.sender === 'user' ? 'left' : 'right';
        var name = m.sender === 'staff' ? (m.staffName || who.staff) : who[m.sender];
        var html = '<div class="inbox-msg ' + side + ' ' + m.sender + '">' +
            '<div class="inbox-meta">' + esc(name) + ' · ' + timeFmt.format(new Date(m.at)) + '</div>';
        if (m.img) html += '<img class="inbox-img" src="' + esc(m.img) + '" alt="Ảnh khách gửi" />';
        var body = m.img ? String(m.content || '').replace(/^\[Ảnh\]\s*/, '') : m.content;
        if (body) html += '<div class="inbox-bubble">' + esc(body).replace(/\n/g, '<br>') + '</div>';
        if (m.products && m.products.length) {
            html += '<div class="inbox-products">' + m.products.map(function (p) {
                return '<a href="' + esc(p.url) + '" target="_blank">' + esc(p.name) + ' · ' + money.format(p.price) + ' ₫</a>';
            }).join('') + '</div>';
        }
        return html + '</div>';
    }

    function render() {
        var atBottom = thread.scrollHeight - thread.scrollTop - thread.clientHeight < 80;
        thread.innerHTML = messages.length ? messages.map(row).join('')
            : '<div class="text-center text-muted py-5">Chưa có tin nhắn.</div>';
        if (atBottom || !render.done) thread.scrollTop = thread.scrollHeight;
        render.done = true;
    }

    function setMode(mode) {
        if (!modeBadge || !mode) return;
        var human = mode === 'human';
        modeBadge.textContent = human ? 'Nhân viên đang chat' : 'Bot đang trả lời';
        modeBadge.className = 'badge fs-6 ' + (human ? 'bg-primary' : 'bg-secondary');
    }

    function load() {
        var after = messages.length ? messages[messages.length - 1].id : 0;
        return fetch(root.dataset.messagesUrl + '?after=' + after, { headers: { 'Accept': 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
            .then(function (data) {
                setMode(data.mode);
                if (data.messages.length || !render.done) {
                    var known = {};
                    messages.forEach(function (m) { known[m.id] = true; });
                    data.messages.forEach(function (m) { if (!known[m.id]) messages.push(m); });
                    render();
                }
            })
            .catch(function () { /* thử lại lần sau */ });
    }

    if (form) {
        form.addEventListener('submit', function (e) {
            e.preventDefault();
            var value = text.value.trim();
            if (!value || sending) return;
            sending = true;
            var fd = new FormData();
            fd.append('text', value);
            fetch(root.dataset.sendUrl, {
                method: 'POST',
                headers: { 'RequestVerificationToken': tokenInput.value, 'X-Requested-With': 'XMLHttpRequest' },
                body: fd
            })
                .then(function (r) {
                    if (r.ok) {
                        text.value = '';
                        r.json().then(function (d) { if (d && d.warning) alert(d.warning); }).catch(function () { });
                        return load();
                    }
                    return r.json().then(function (d) { alert(d.error || 'Gửi tin thất bại.'); });
                })
                .catch(function () { alert('Gửi tin thất bại, vui lòng thử lại.'); })
                .finally(function () { sending = false; text.focus(); });
        });
        // Enter để gửi, Shift+Enter xuống dòng
        text.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); form.requestSubmit(); }
        });
    }

    load();
    setInterval(load, 3000);
})();
