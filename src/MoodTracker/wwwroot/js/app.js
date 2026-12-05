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
