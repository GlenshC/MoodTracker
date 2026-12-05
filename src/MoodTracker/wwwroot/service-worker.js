self.addEventListener('install', event => {
  self.skipWaiting();
  event.waitUntil(
    caches.open('moodtracker-shell-v1').then(cache => cache.addAll([
      './',
      'index.html',
      'css/app.css',
      'js/app.js',
      'manifest.webmanifest',
      'icon-192.png',
      'favicon.png'
    ]).catch(() => { }))
  );
});

self.addEventListener('activate', event => {
  event.waitUntil(self.clients.claim());
});

self.addEventListener('fetch', event => {
  if (event.request.method !== 'GET') return;
  const url = new URL(event.request.url);
  // Don't cache API calls (Supabase) or dynamic framework requests aggressively beyond fallback.
  if (url.origin !== self.location.origin) return;
  event.respondWith(
    caches.match(event.request).then(cached => {
      const fetchPromise = fetch(event.request).then(response => {
        const copy = response.clone();
        caches.open('moodtracker-shell-v1').then(cache => cache.put(event.request, copy)).catch(() => {});
        return response;
      }).catch(() => cached);
      return cached || fetchPromise;
    })
  );
});
