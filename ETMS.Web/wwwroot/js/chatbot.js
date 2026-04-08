// ── ETMS Azure AI Chatbot ──

let chatTyping = false;

// ── Toggle open/close ──
function toggleChat() {
    const win = document.getElementById('chat-window');
    if (!win) return;

    if (win.classList.contains('open')) {
        win.classList.remove('open');
        win.style.display = 'none';
    } else {
        win.classList.add('open');
        win.style.display = 'flex';
        const badge = document.getElementById('chat-unread');
        if (badge) badge.style.display = 'none';
        setTimeout(() => {
            const input = document.getElementById('chat-input');
            if (input) input.focus();
        }, 100);
    }
}

function addMessage(html, sender) {
    const box = document.getElementById('chat-messages');
    if (!box) return;
    const d = document.createElement('div');
    d.className = 'msg ' + sender;
    d.innerHTML = html.replace(/\n/g, '<br>');
    box.appendChild(d);
    box.scrollTop = box.scrollHeight;
}

function showTyping() {
    const box = document.getElementById('chat-messages');
    if (!box) return;
    const d = document.createElement('div');
    d.className = 'typing-indicator';
    d.id = 'typing';
    d.innerHTML =
        '<div class="typing-dot"></div>' +
        '<div class="typing-dot"></div>' +
        '<div class="typing-dot"></div>';
    box.appendChild(d);
    box.scrollTop = box.scrollHeight;
}

function removeTyping() {
    const t = document.getElementById('typing');
    if (t) t.remove();
}

function addChips(chips) {
    const box = document.getElementById('chat-messages');
    if (!box) return;
    const existing = document.getElementById('quick-replies');
    if (existing) existing.remove();
    const d = document.createElement('div');
    d.className = 'quick-replies';
    d.id = 'quick-replies';
    chips.forEach(c => {
        const b = document.createElement('button');
        b.className = 'chip';
        b.textContent = c;
        b.onclick = () => { d.remove(); sendMessage(c); };
        d.appendChild(b);
    });
    box.appendChild(d);
    box.scrollTop = box.scrollHeight;
}

function addDownloadButtons(pdfUrl, excelUrl) {
    const box = document.getElementById('chat-messages');
    if (!box) return;
    const d = document.createElement('div');
    d.className = 'download-row';
    if (pdfUrl) {
        const a = document.createElement('a');
        a.href = pdfUrl;
        a.target = '_blank';
        a.className = 'btn-download btn-pdf';
        a.innerHTML = '📄 Download PDF';
        d.appendChild(a);
    }
    if (excelUrl) {
        const a = document.createElement('a');
        a.href = excelUrl;
        a.target = '_blank';
        a.className = 'btn-download btn-excel';
        a.innerHTML = '📊 Download Excel';
        d.appendChild(a);
    }
    box.appendChild(d);
    box.scrollTop = box.scrollHeight;
}

function getChips(role) {
    switch (role) {
        case 'HR':
            return ['Total transfers', 'Show delayed',
                'Pending approvals', 'Generate report'];
        case 'HOD':
            return ['Pending my approval', 'Department transfers',
                'Open positions', 'Export report'];
        case 'Manager':
            return ['Pending my approval', 'My team transfers',
                'Most urgent', 'Export report'];
        default:
            return ['My transfer status', 'How to create request?',
                'Who approves?', 'Contact HR'];
    }
}

function setDisabled(val) {
    const input = document.getElementById('chat-input');
    const btn = document.getElementById('chat-send-btn');
    if (input) input.disabled = val;
    if (btn) btn.disabled = val;
    chatTyping = val;
}

async function sendMessage(text) {
    if (chatTyping) return;
    const input = document.getElementById('chat-input');
    const msg = text || (input ? input.value.trim() : '');
    if (!msg) return;
    if (input) input.value = '';

    const qr = document.getElementById('quick-replies');
    if (qr) qr.remove();

    addMessage(msg, 'user');
    showTyping();
    setDisabled(true);

    try {
        const res = await fetch('/Chatbot/Ask', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ message: msg })
        });

        const data = await res.json();
        removeTyping();
        setDisabled(false);

        if (data.success) {
            addMessage(data.reply, 'bot');
            if (data.hasPdf || data.hasExcel)
                addDownloadButtons(data.pdfUrl, data.excelUrl);
            const role = document.getElementById('chat-window')
                ?.dataset.role || 'Employee';
            addChips(getChips(role));
        } else {
            addMessage('Sorry, something went wrong. Try again.', 'bot');
        }
    } catch (err) {
        removeTyping();
        setDisabled(false);
        addMessage('Connection error. Please try again.', 'bot');
        console.error('Chatbot error:', err);
    }
}

// ── Init ──
document.addEventListener('DOMContentLoaded', () => {
    // Make sure window is hidden on load
    const win = document.getElementById('chat-window');
    if (win) {
        win.style.display = 'none';
        win.classList.remove('open');
    }

    // Enter key to send
    const input = document.getElementById('chat-input');
    if (input) {
        input.addEventListener('keydown', e => {
            if (e.key === 'Enter' && !chatTyping) sendMessage();
        });
    }

    // Show initial chips after 500ms
    setTimeout(() => {
        const role = document.getElementById('chat-window')
            ?.dataset.role || 'Employee';
        addChips(getChips(role));
    }, 600);
});