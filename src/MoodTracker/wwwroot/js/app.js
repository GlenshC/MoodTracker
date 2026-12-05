window.moodApp = {
    get: (key) => localStorage.getItem(key),
    set: (key, value) => localStorage.setItem(key, value),
    remove: (key) => localStorage.removeItem(key),
    focusById: (id) => { const el = document.getElementById(id); if (el) el.focus(); },
    downloadText: (filename, content, contentType) => {
        const blob = new Blob([content], { type: contentType || 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = filename;
        a.click();
        URL.revokeObjectURL(url);
    },
    getNotificationPermission: () => {
        if (!('Notification' in window)) return 'unsupported';
        return Notification.permission;
    },
    requestNotificationPermission: async () => {
        if (!('Notification' in window)) return 'unsupported';
        return await Notification.requestPermission();
    },
    showNotification: (title, body) => {
        if (!('Notification' in window)) return false;
        if (Notification.permission !== 'granted') return false;
        new Notification(title, { body });
        return true;
    },
    getTheme: () => localStorage.getItem('moodtracker.theme') || 'system',
    setTheme: (theme) => {
        localStorage.setItem('moodtracker.theme', theme || 'system');
        window.moodApp.applyTheme(theme || 'system');
    },
    applyTheme: (theme) => {
        const t = theme || localStorage.getItem('moodtracker.theme') || 'system';
        const prefersDark = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
        const resolved = t === 'system' ? (prefersDark ? 'dark' : 'light') : t;
        document.documentElement.setAttribute('data-theme', resolved);
        document.documentElement.style.colorScheme = resolved;
        const meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.setAttribute('content', resolved === 'dark' ? '#18211c' : '#f7f8f6');
    },
    initTheme: () => {
        window.moodApp.applyTheme(localStorage.getItem('moodtracker.theme') || 'system');
        if (window.matchMedia) {
            window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => {
                const t = localStorage.getItem('moodtracker.theme') || 'system';
                if (t === 'system') window.moodApp.applyTheme('system');
            });
        }
    },
    clearLocalData: () => {
        const keep = new Set(['moodtracker.session']);
        const keys = [];
        for (let i = 0; i < localStorage.length; i++) keys.push(localStorage.key(i));
        keys.filter(k => k && k.startsWith('moodtracker.') && !keep.has(k)).forEach(k => localStorage.removeItem(k));
    },
    registerSw: async () => {
        try {
            if ('serviceWorker' in navigator) {
                await navigator.serviceWorker.register('service-worker.js');
            }
        } catch { /* offline support is best-effort */ }
    }
};

// Simple focus trap for modal/dialog
window.moodApp._trap = null;
window.moodApp.trapFocus = (containerSelector) => {
    const container = document.querySelector(containerSelector);
    if (!container) return;
    const selector = 'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])';
    const handler = (e) => {
        if (e.key !== 'Tab') return;
        const nodes = Array.from(container.querySelectorAll(selector)).filter(el => !el.disabled && el.offsetParent !== null);
        if (nodes.length === 0) return;
        const first = nodes[0];
        const last = nodes[nodes.length - 1];
        if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
        else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    };
    window.moodApp._trap = { container, handler };
    container.addEventListener('keydown', handler);
};
window.moodApp.releaseFocusTrap = (containerSelector) => {
    if (!window.moodApp._trap) return;
    try { window.moodApp._trap.container.removeEventListener('keydown', window.moodApp._trap.handler); } catch { }
    window.moodApp._trap = null;
};

window.moodApp.initOfflineBanner = () => {
    const el = () => document.getElementById('offline-banner');
    const update = () => { const b = el(); if (b) b.style.display = navigator.onLine ? 'none' : 'block'; };
    window.addEventListener('online', update);
    window.addEventListener('offline', update);
    document.addEventListener('DOMContentLoaded', update);
    setTimeout(update, 0);
    setTimeout(update, 1500);
    setTimeout(update, 4000);
};
