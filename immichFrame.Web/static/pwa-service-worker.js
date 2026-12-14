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
//    /_app/immutable/* (content-hashed names) is answered from the saved copy first.
//  - Slow or dead links: every request has a deadline for its response headers
//    (NET_TIMEOUT_MS; page, app files and the asset list FAST_TIMEOUT_MS). Past it the request
//    counts as offline and the saved copy answers. Afterwards the worker stays offline and answers
//    from the copies at once, while a small probe checks the server every PROBE_EVERY_MS; the
//    first non-5xx answer ends it (a 5xx from a proxy or tunnel means the backend is still down).
//    A body that stops arriving for STALL_MS is failed (never closed as complete, so never cached).
//    /api/Admin is never cached but gets the same deadline (the page awaits /api/Admin/Status
//    before it shows anything, so a hanging request would leave it blank).
//  - The page gets each response as soon as it arrives; copies are saved in the background.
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

const NET_TIMEOUT_MS = 25000;   // photo / info / other API: response headers within this, else offline
const FAST_TIMEOUT_MS = 15000;  // page, app files, asset list, config, admin
const PROBE_EVERY_MS = 20000;   // while offline: how often to check the server
const STALL_MS = 20000;         // no body bytes for this long: the link died mid-download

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
        const r = await timed(authFetch, FAST_TIMEOUT_MS)(new Request(self.location.origin + '/api/Config'));
        if (r.ok) {
            const on = !!(await r.clone().json()).offlineMode;
            await setOfflineMode(on, null);                  // activate warms the shell itself
            if (on) await putCopy(self.location.origin + '/api/Config', r);   // same key as configAnswer
        }
    } catch (e) { /* offline: keep the remembered value */ }
    return isOfflineMode();
}

// Link state: set when a request fails or times out, cleared by any answer from the server.
// While set, requests are answered from the saved copies without waiting for deadlines.
let linkDown = false;
let lastProbe = 0;
function probe() {
    if (Date.now() - lastProbe < PROBE_EVERY_MS) return;
    lastProbe = Date.now();
    const ctl = new AbortController();
    const timer = setTimeout(() => ctl.abort(), FAST_TIMEOUT_MS);
    fetch(self.location.origin + '/', { cache: 'no-store', signal: ctl.signal })
        .then((r) => { if (r.status < 500) linkDown = false; })   // 5xx = proxy/tunnel without backend
        .catch(() => {})
        .finally(() => clearTimeout(timer));
}
function markDown() { linkDown = true; lastProbe = Date.now(); }

// Pass the body through, but fail it if no bytes arrive for STALL_MS.
function guardBody(r) {
    if (!r.body || r.status === 204 || r.status === 304) return r;
    const reader = r.body.getReader();
    const stream = new ReadableStream({
        pull(ctrl) {
            return new Promise((resolve, reject) => {
                // On a stall, cancel() resolves the pending read with done=true: ignore it, so the
                // truncated body errors instead of closing as complete (and is never cached).
                let stalled = false;
                const timer = setTimeout(() => {
                    stalled = true;
                    markDown();
                    reader.cancel().catch(() => {});
                    reject(new Error('download stalled'));
                }, STALL_MS);
                reader.read().then(({ done, value }) => {
                    if (stalled) return;
                    clearTimeout(timer);
                    if (done) ctrl.close(); else ctrl.enqueue(value);
                    resolve();
                }, (err) => { clearTimeout(timer); reject(err); });
            }).catch((err) => ctrl.error(err));
        },
        cancel() { return reader.cancel().catch(() => {}); }
    });
    return new Response(stream, { status: r.status, statusText: r.statusText, headers: r.headers });
}

// fetcher with a deadline for the response headers (the body may take longer, see guardBody).
// Rejects at once while the link is down; the caller answers from the saved copies.
function timed(fetcher, ms) {
    return (request) => {
        if (linkDown) { probe(); return Promise.reject(new Error('offline')); }
        const ctl = new AbortController();
        let timer;
        const deadline = new Promise((_, reject) => {
            timer = setTimeout(() => { ctl.abort(); reject(new Error('timeout')); }, ms);
        });
        let req;
        try {
            // A navigation request cannot be copied with a new signal: rebuild it.
            req = request.mode === 'navigate'
                ? new Request(request.url, { credentials: 'same-origin', signal: ctl.signal })
                : new Request(request, { signal: ctl.signal });
        } catch (e) { req = request; }   // no abort then, but the deadline still answers
        return Promise.race([Promise.resolve(fetcher(req)), deadline]).then(
            (r) => { if (r.status < 500) linkDown = false; return guardBody(r); },
            (err) => { markDown(); throw err; })
            .finally(() => clearTimeout(timer));
    };
}
const netFetch = timed(fetch, NET_TIMEOUT_MS);
const fastFetch = timed(fetch, FAST_TIMEOUT_MS);
const netAuthFetch = timed((r) => authFetch(r), NET_TIMEOUT_MS);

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
        { method: request.method, headers, mode: 'cors', credentials: 'same-origin', signal: request.signal }));
}

// A cached photo is only usable offline together with its asset JSON.
async function ensureMeta(id, search = '') {
    const key = self.location.origin + META_PREFIX + id;
    if (await fromCache(key)) return;
    try {
        const r = await netAuthFetch(new Request(self.location.origin + '/api/Asset/' + id + '/AssetInfo' + search));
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
        try { res = await fastFetch(new Request(url, { cache: 'no-cache' })); } catch (e) { return; }   // offline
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

// Network first; on success keep a copy; offline (error, timeout or 5xx) answer from the copy.
// Returns null when offline with nothing to answer (and no 5xx response to pass on).
// The page gets the response at once and the copy is saved in the background: on a frame with
// slow storage, saving first delayed each photo by seconds.
async function networkFirst(request, { photo = false, fetcher = netFetch, keep = ignore } = {}) {
    const url = new URL(request.url);
    const key = keyOf(url);
    let response = null;
    try {
        response = await fetcher(request);
        if (response.ok && response.status !== 206) {
            keep(putCopy(key, response.clone())
                .then(() => photo && ensureMeta(idOf(url.pathname), url.search))
                .then(() => photo && prunePhotos()));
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

async function assetInfo(request, path, keep = ignore) {
    const r = await networkFirst(request, { keep });
    if (r && r.status < 500) return r;
    const kind = path.split('/')[4];
    if (kind === 'AssetFaces' || kind === 'AlbumInfo') return jsonResponse('[]');
    return (await fromCache(self.location.origin + META_PREFIX + idOf(path))) || jsonResponse('{}');
}

async function assetList(request, keep = ignore) {
    try {
        const response = await fastFetch(request);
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
    if (path.startsWith('/api/Admin') || path.startsWith('/admin')) {
        // Never cached, but with a deadline: the page awaits /api/Admin/Status before it shows
        // anything (it handles a failure, but a request that hangs leaves the frame blank).
        return fastFetch(request).catch(() => Response.error());
    }

    // Photo / video file: existing auth logic (authFetch), plus offline copy
    if (PHOTO_RE.test(path)) return orError(networkFirst(request, { photo: true, fetcher: netAuthFetch, keep }));
    if (INFO_RE.test(path)) return assetInfo(request, path, keep);
    if (path === '/api/Asset') return assetList(request, keep);
    if (path.startsWith('/_app/immutable/')) {
        // Content-hashed file names never change: the saved copy first, the network only if missing.
        return fromCache(keyOf(url)).then((c) => c || orError(networkFirst(request, { fetcher: fastFetch, keep })));
    }
    if (request.mode === 'navigate') {
        return networkFirst(request, { fetcher: fastFetch, keep }).then(async (r) =>
            (r && r.status < 500) ? r : ((await fromCache(self.location.origin + '/')) || r || Response.error()));
    }
    return orError(networkFirst(request, { fetcher: path.startsWith('/api/') ? netFetch : fastFetch, keep }));
}

// /api/Config: learn the OfflineMode setting from every answer; offline, the saved copy.
async function configAnswer(request, keep = ignore) {
    try {
        const response = await ((await isOfflineMode()) ? fastFetch : fetch)(request);
        if (response.status < 500) linkDown = false;         // the server answered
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
