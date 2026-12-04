window.moodApp = {
    get: (key) => localStorage.getItem(key),
    set: (key, value) => localStorage.setItem(key, value),
    remove: (key) => localStorage.removeItem(key),
    focusById: (id) => { const el = document.getElementById(id); if (el) el.focus(); },
    downloadText: (filename, content) => {
        const blob = new Blob([content], { type: 'application/json' });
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
    }
};
