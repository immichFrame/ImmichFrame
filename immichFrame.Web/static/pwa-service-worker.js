// Service worker for ImmichFrame PWA
//
// Offline support (opt-in, setting OfflineMode, default off; read from /api/Config): the frame
// keeps running from recently shown photos when the server cannot be reached (no response, or any 5xx from a reverse proxy / tunnel). 4xx is passed through, so an
// auth failure is never masked by cached content. Everything is kept in CACHE_NAME; cache keys
// ignore the query string (clientIdentifier varies). /admin and /api/Admin are never cached.
//  - Photos (/api/Asset/{id}/Asset): kept, at most MAX_PHOTOS (oldest dropped). Offline and never
//    cached (it was in the batch fetched while online): a random cached photo, otherwise the
//    slideshow errors out or stalls until that batch is used up.
//  - Asset list (/api/Asset): each asset's JSON is kept; offline, a random batch of assets whose
//    photo is cached. A cached photo whose JSON was not seen gets it from AssetInfo (same fields).
//  - AssetFaces / AlbumInfo / AssetInfo: kept; offline with no copy, [] (faces/album) or the
//    cached asset JSON (info), so the slideshow keeps advancing.
//  - App shell: saved on activate (index + every app file it references) and on use.
// With OfflineMode off this worker behaves as before and nothing is stored; switching it off
// deletes what was stored.
const CACHE_NAME = 'immichframe-v1';

// Store auth secret for video streaming requests
let authSecret = null;
let authSecretResolvers = [];

self.addEventListener('install', (event) => {
    console.log('Service worker installing...');
    event.waitUntil(self.skipWaiting());
});

self.addEventListener('activate', (event) => {
    console.log('Service worker activating...');
    event.waitUntil(
        caches.keys().then((cacheNames) => {
            return Promise.all(
                cacheNames.map((cacheName) => {
                    if (cacheName !== CACHE_NAME) {
                        return caches.delete(cacheName);
                    }
                })
            );
        }).then(() => self.clients.claim())
            // Offline support (if enabled): save the app shell now (the first page load happens
            // before this worker controls the page) and fill in details for photos that lack them.
            .then(() => learnOfflineMode())
            .then((on) => on && warmShell().catch(() => {}).then(() => backfillMeta()))
            .catch(() => {})
    );
});

// Listen for auth secret updates from the main app
self.addEventListener('message', (event) => {
    if (event.data && event.data.type === 'SET_AUTH_SECRET') {
        authSecret = event.data.authSecret;
        // Resolve any pending auth requests
        authSecretResolvers.forEach(resolve => resolve(authSecret));
        authSecretResolvers = [];
    }
});

// Request auth secret from clients if not available
async function getAuthSecret(timeoutMs = 2000) {
    if (authSecret) return authSecret;

    // Request auth from all clients
    const clients = await self.clients.matchAll({ type: 'window' });
    clients.forEach(client => {
        client.postMessage({ type: 'REQUEST_AUTH_SECRET' });
    });

    return new Promise((resolve) => {
        const timeout = setTimeout(() => {
            // Remove this resolver and resolve with current value (may be null)
            const index = authSecretResolvers.indexOf(resolveAuth);
            if (index > -1) authSecretResolvers.splice(index, 1);
            resolve(authSecret);
        }, timeoutMs);

        const resolveAuth = (secret) => {
            clearTimeout(timeout);
            resolve(secret);
        };

        authSecretResolvers.push(resolveAuth);
    });
}

// ---------------------------------------------------------------------------------------------
// Offline support
// ---------------------------------------------------------------------------------------------
const MAX_PHOTOS = 500;
const OFFLINE_BATCH = 25;
const META_PREFIX = '/__offline/asset/';
const PHOTO_RE = /^\/api\/Asset\/[^/]+\/Asset$/;
const INFO_RE = /^\/api\/Asset\/[^/]+\/(AssetInfo|AlbumInfo|AssetFaces)$/;
const ASSET_RE = /["'(`]((?:\.{1,2}\/|\/)[^"'()`\s?#]+\.(?:js|css|woff2?|ttf|svg|png|webp|ico|webmanifest))/g;

const MODE_KEY = '/__offline/mode';
const store = () => caches.open(CACHE_NAME);
const keyOf = (url) => url.origin + url.pathname;
const idOf = (pathname) => pathname.split('/')[3];
// Background work started while answering a fetch; keep(promise) extends the event's lifetime.
const ignore = (p) => p.catch(() => {});
const jsonResponse = (body, extra = {}) => new Response(body,
    { status: 200, headers: { 'Content-Type': 'application/json', ...extra } });

// OfflineMode setting: learned from /api/Config, remembered in the cache so a frame that
// restarts without the server still knows it. Off (or unknown) = original behaviour.
let offlineMode = null;
async function isOfflineMode() {
    if (offlineMode === null) {
        const r = await caches.match(self.location.origin + MODE_KEY);
        const stored = !!r && (await r.text()) === 'on';
        if (offlineMode === null) offlineMode = stored;      // a newer value may have arrived meanwhile
    }
    return offlineMode;
}
async function setOfflineMode(on, keep = ignore) {
    if (on === await isOfflineMode()) return;
    offlineMode = on;
    if (on) {
        await (await store()).put(self.location.origin + MODE_KEY, new Response('on'));
        if (keep) keep(warmShell());                         // just enabled: save the app shell now
    } else {
        await caches.delete(CACHE_NAME);                     // switched off: remove everything stored
    }
}
async function learnOfflineMode() {
    try {
        const r = await authFetch(new Request(self.location.origin + '/api/Config'));
        if (r.ok) {
            const on = !!(await r.clone().json()).offlineMode;
            await setOfflineMode(on, null);                  // activate warms the shell itself
            if (on) await putCopy(self.location.origin + '/api/Config', r);   // same key as configAnswer
        }
    } catch (e) { /* offline: keep the remembered value */ }
    return isOfflineMode();
}

async function putCopy(key, response) {
    if (!offlineMode) return;                                 // never store anything when off
    try { await (await store()).put(key, response); } catch (e) { /* quota etc: not fatal */ }
}
async function fromCache(key) {
    return (await store()).match(key);
}
async function cachedPhotoKeys() {
    return (await (await store()).keys()).filter((r) => PHOTO_RE.test(new URL(r.url).pathname));
}
async function prunePhotos() {
    const keys = await cachedPhotoKeys();                    // insertion order: oldest first
    const extra = keys.length - MAX_PHOTOS;
    if (extra <= 0) return;
    const cache = await store();
    for (const req of keys.slice(0, extra)) {
        const id = idOf(new URL(req.url).pathname);
        await cache.delete(req);
        await cache.delete(self.location.origin + META_PREFIX + id);
        for (const kind of ['AssetInfo', 'AlbumInfo', 'AssetFaces']) {
            await cache.delete(self.location.origin + '/api/Asset/' + id + '/' + kind);
        }
    }
}
async function anyCachedPhoto() {
    const keys = await cachedPhotoKeys();
    if (!keys.length) return null;
    return (await store()).match(keys[Math.floor(Math.random() * keys.length)]);
}

// Same request with the auth secret, when one is set (the existing video-streaming logic).
async function authFetch(request) {
    const secret = await getAuthSecret();
    if (!secret) return fetch(request);
    const headers = new Headers(request.headers);
    headers.set('Authorization', 'Bearer ' + secret);
    return fetch(new Request(request.url,
        { method: request.method, headers, mode: 'cors', credentials: 'same-origin' }));
}

// A cached photo is only usable offline together with its asset JSON.
async function ensureMeta(id, search = '') {
    const key = self.location.origin + META_PREFIX + id;
    if (await fromCache(key)) return;
    try {
        const r = await authFetch(new Request(self.location.origin + '/api/Asset/' + id + '/AssetInfo' + search));
        if (r.ok) await putCopy(key, jsonResponse(await r.text()));
    } catch (e) { /* offline: try again later */ }
}
async function backfillMeta() {
    for (const req of await cachedPhotoKeys()) await ensureMeta(idOf(new URL(req.url).pathname));
}

// Save "/" and the app files it references (followed through JS/CSS imports).
async function warmShell() {
    if (!offlineMode) return;
    const origin = self.location.origin;
    const cache = await store();
    const queue = [origin + '/'];
    const seen = new Set();
    while (queue.length && seen.size < 400) {
        const url = queue.shift();
        if (seen.has(url)) continue;
        seen.add(url);
        let res;
        try { res = await fetch(url, { cache: 'no-cache' }); } catch (e) { return; }   // offline
        if (!res.ok) continue;
        await putCopy(url, res.clone());
        if (!/html|javascript|css/.test(res.headers.get('Content-Type') || '')) continue;
        const text = await res.text();
        for (const m of text.matchAll(ASSET_RE)) {
            const u = new URL(m[1], url);
            const p = u.pathname;
            if (u.origin !== origin || p.startsWith('/api/') || p.startsWith('/admin')) continue;
            if (p === '/pwa-service-worker.js') continue;
            queue.push(origin + p);
        }
    }
}

// Network first; on success keep a copy; offline (error or 5xx) answer from the copy.
// Returns null when offline with nothing to answer (and no 5xx response to pass on).
async function networkFirst(request, { photo = false, fetcher = fetch, keep = ignore } = {}) {
    const url = new URL(request.url);
    const key = keyOf(url);
    let response = null;
    try {
        response = await fetcher(request);
        if (response.ok && response.status !== 206) {
            await putCopy(key, response.clone());
            if (photo) keep(ensureMeta(idOf(url.pathname), url.search).then(prunePhotos));
            return response;
        }
        if (response.status < 500) return response;
    } catch (err) { /* offline */ }
    const cached = await fromCache(key);
    if (cached) return cached;
    if (photo) { const any = await anyCachedPhoto(); if (any) return any; }
    return response;
}
const orError = (p) => p.then((r) => r || Response.error());

async function assetInfo(request, path) {
    const r = await networkFirst(request);
    if (r && r.status < 500) return r;
    const kind = path.split('/')[4];
    if (kind === 'AssetFaces' || kind === 'AlbumInfo') return jsonResponse('[]');
    return (await fromCache(self.location.origin + META_PREFIX + idOf(path))) || jsonResponse('{}');
}

async function assetList(request, keep = ignore) {
    try {
        const response = await fetch(request);
        if (response.status >= 500) return offlineBatch();
        if (response.ok) {
            keep(response.clone().json().then(async (list) => {
                if (!Array.isArray(list)) return;
                for (const a of list) {
                    if (a && a.id) {
                        await putCopy(self.location.origin + META_PREFIX + a.id, jsonResponse(JSON.stringify(a)));
                    }
                }
            }));
        }
        return response;
    } catch (err) {
        return offlineBatch();
    }
}

async function offlineBatch() {
    const ids = (await cachedPhotoKeys()).map((r) => idOf(new URL(r.url).pathname));
    for (let i = ids.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [ids[i], ids[j]] = [ids[j], ids[i]];
    }
    const batch = [];
    for (const id of ids) {
        const m = await fromCache(self.location.origin + META_PREFIX + id);
        if (m) batch.push(await m.json());
        if (batch.length >= OFFLINE_BATCH) break;
    }
    return jsonResponse(JSON.stringify(batch), { 'X-ImmichFrame-Offline': String(batch.length) });
}

// Requests answered with offline support; null = use the basic strategy below.
function offlineAnswer(request, keep = ignore) {
    if (request.method !== 'GET') return null;
    const url = new URL(request.url);
    if (url.origin !== self.location.origin) return null;
    const path = url.pathname;
    if (path.startsWith('/api/Admin') || path.startsWith('/admin')) return null;

    // Photo / video file: existing auth logic (authFetch), plus offline copy
    if (PHOTO_RE.test(path)) return orError(networkFirst(request, { photo: true, fetcher: authFetch, keep }));
    if (INFO_RE.test(path)) return assetInfo(request, path);
    if (path === '/api/Asset') return assetList(request, keep);
    if (request.mode === 'navigate') {
        return networkFirst(request).then(async (r) =>
            (r && r.status < 500) ? r : ((await fromCache(self.location.origin + '/')) || r || Response.error()));
    }
    return orError(networkFirst(request));
}

// /api/Config: learn the OfflineMode setting from every answer; offline, the saved copy.
async function configAnswer(request, keep = ignore) {
    try {
        const response = await fetch(request);
        if (response.ok) {
            const on = !!(await response.clone().json()).offlineMode;
            await setOfflineMode(on, keep);
            if (on) await putCopy(keyOf(new URL(request.url)), response.clone());
            return response;
        }
        if (response.status < 500 || !(await isOfflineMode())) return response;
    } catch (err) {
        if (!(await isOfflineMode())) throw err;
    }
    return (await fromCache(keyOf(new URL(request.url)))) || Response.error();
}

// The original behaviour (OfflineMode off): auth header for asset files, else network first.
function originalAnswer(request) {
    if (PHOTO_RE.test(new URL(request.url).pathname)) return authFetch(request);
    return fetch(request).catch(() => caches.match(request));
}

self.addEventListener('fetch', (event) => {
    const request = event.request;
    const keep = (p) => { event.waitUntil(ignore(p)); };
    const url = new URL(request.url);
    if (request.method === 'GET' && url.origin === self.location.origin && url.pathname === '/api/Config') {
        event.respondWith(configAnswer(request, keep));
        return;
    }
    event.respondWith((async () => {
        const answer = (await isOfflineMode()) ? offlineAnswer(request, keep) : null;
        return answer || originalAnswer(request);
    })());
});
