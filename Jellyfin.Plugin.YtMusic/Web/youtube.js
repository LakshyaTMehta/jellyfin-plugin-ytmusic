// YouTube page controller, loaded by jellyfin-web through data-controller="__plugin/ytmusic.js".
// Plain DOM APIs only; all text from YouTube is set with textContent, never innerHTML.

const PLUGIN_ID = '7e846afc-8679-4ea4-802c-20adf1d6b7fd';
const VIDEO_ID = /^[A-Za-z0-9_-]{11}$/;
const ACTIVE_STATES = ['Queued', 'Downloading', 'Processing', 'Adding'];
const POLL_MS = 2000;

function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) {
        node.className = className;
    }
    if (text !== undefined && text !== null) {
        node.textContent = text;
    }
    return node;
}

function formatDuration(seconds) {
    if (!seconds && seconds !== 0) {
        return '';
    }
    const s = Math.round(seconds);
    const h = Math.floor(s / 3600);
    const m = Math.floor((s % 3600) / 60);
    const sec = String(s % 60).padStart(2, '0');
    return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${sec}` : `${m}:${sec}`;
}

// ApiClient.ajax rejects with the fetch Response on HTTP errors; turn it into a readable message.
async function errorMessage(err) {
    if (err && typeof err.text === 'function') {
        try {
            const body = (await err.text()).trim();
            if (body) {
                try {
                    const parsed = JSON.parse(body);
                    return typeof parsed === 'string' ? parsed : (parsed.title || parsed.detail || body);
                } catch {
                    return body;
                }
            }
        } catch {
            // fall through
        }
        return `Request failed (${err.status}).`;
    }
    return (err && err.message) || String(err);
}

function api(method, path, query, body) {
    const url = ApiClient.getUrl(path, query || {});
    const options = { type: method, url: url, dataType: 'json' };
    if (body !== undefined) {
        options.data = JSON.stringify(body);
        options.contentType = 'application/json';
    }
    if (method === 'GET') {
        return ApiClient.getJSON(url);
    }
    // 204 responses have no JSON body.
    if (method === 'PUT' || method === 'DELETE') {
        delete options.dataType;
    }
    return ApiClient.ajax(options);
}

export default function (view) {
    const $ = (selector) => view.querySelector(selector);
    const notice = $('.ytm-notice');
    const grid = $('.ytm-grid');
    const status = $('.ytm-status');
    const moreBox = $('.ytm-more');
    const queryInput = $('.ytm-query');
    const player = $('.ytm-player');
    const jobsList = $('.ytm-jobs');
    const badge = $('.ytm-badge');

    let currentQuery = '';
    let currentPage = 1;
    let searching = false;
    let pollTimer = null;
    let activeTab = 'search';
    // videoId -> latest job, so card buttons reflect downloads in progress.
    const jobsByVideo = new Map();
    // videoId -> download button of the visible card.
    const buttonsByVideo = new Map();

    function showNotice(text, isError) {
        notice.textContent = text;
        notice.classList.toggle('ytm-notice-error', !!isError);
        notice.hidden = !text;
    }

    function setStatus(text) {
        status.textContent = text || '';
        status.hidden = !text;
    }

    // ---- Tabs -------------------------------------------------------------

    function selectTab(name) {
        activeTab = name;
        view.querySelectorAll('.ytm-tab').forEach((tab) => {
            const on = tab.dataset.tab === name;
            tab.classList.toggle('ytm-tab-active', on);
            tab.setAttribute('aria-selected', on ? 'true' : 'false');
        });
        view.querySelectorAll('.ytm-panel').forEach((panel) => {
            panel.hidden = panel.dataset.panel !== name;
        });
        if (name === 'downloads') {
            refreshJobs();
        } else if (name === 'settings') {
            loadSettings();
        }
    }

    view.querySelectorAll('.ytm-tab').forEach((tab) => {
        tab.addEventListener('click', () => selectTab(tab.dataset.tab));
    });

    // ---- Player -----------------------------------------------------------

    function play(result) {
        if (!VIDEO_ID.test(result.Id)) {
            return;
        }
        const frame = $('.ytm-player-frame');
        frame.replaceChildren();
        const iframe = document.createElement('iframe');
        iframe.src = `https://www.youtube-nocookie.com/embed/${result.Id}?autoplay=1&rel=0`;
        iframe.title = result.Title;
        iframe.allow = 'autoplay; encrypted-media; picture-in-picture; fullscreen';
        iframe.allowFullscreen = true;
        // YouTube embeds refuse to play without a referrer.
        iframe.referrerPolicy = 'strict-origin-when-cross-origin';
        frame.appendChild(iframe);
        $('.ytm-player-title').textContent = result.Title;
        player.hidden = false;
        player.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    function closePlayer() {
        $('.ytm-player-frame').replaceChildren();
        player.hidden = true;
    }

    $('.ytm-player-close').addEventListener('click', closePlayer);

    // ---- Search -----------------------------------------------------------

    function setButtonState(button, result) {
        const job = jobsByVideo.get(result.Id);
        button.disabled = false;
        if (result.InLibrary || (job && job.State === 'Done')) {
            button.textContent = 'In library ✓';
            button.disabled = true;
        } else if (job && job.State === 'Downloading') {
            button.textContent = `Downloading ${Math.round(job.Percent)}%`;
            button.disabled = true;
        } else if (job && job.State === 'Processing') {
            button.textContent = 'Saving…';
            button.disabled = true;
        } else if (job && job.State === 'Adding') {
            button.textContent = 'Adding to library…';
            button.disabled = true;
        } else if (job && job.State === 'Queued') {
            button.textContent = 'Queued';
            button.disabled = true;
        } else if (job && job.State === 'Failed') {
            button.textContent = 'Failed, retry';
            button.title = job.Error || '';
        } else {
            button.textContent = 'Download to library';
        }
    }

    async function download(result, button) {
        button.disabled = true;
        button.textContent = 'Queued';
        try {
            const job = await api('POST', `YtMusic/Download/${result.Id}`, { title: result.Title });
            jobsByVideo.set(result.Id, job);
            startPolling();
        } catch (err) {
            showNotice(await errorMessage(err), true);
            setButtonState(button, result);
        }
    }

    async function downloadAll(result, button) {
        button.disabled = true;
        button.textContent = 'Queuing…';
        try {
            const jobs = await api('POST', `YtMusic/DownloadPlaylist/${encodeURIComponent(result.Id)}`);
            jobs.forEach((job) => jobsByVideo.set(job.VideoId, job));
            button.textContent = jobs.length ? `Queued ${jobs.length}` : 'All in library ✓';
            updateCardButtons();
            startPolling();
        } catch (err) {
            showNotice(await errorMessage(err), true);
            button.disabled = false;
            button.textContent = 'Download all';
        }
    }

    function card(result) {
        const isPlaylist = result.Kind === 'Playlist';
        const root = el('article', 'ytm-card' + (isPlaylist ? ' ytm-card-playlist' : ''));

        const thumb = el('button', 'ytm-thumb');
        thumb.type = 'button';
        thumb.title = isPlaylist ? result.Title : `Play ${result.Title}`;
        const img = document.createElement('img');
        img.loading = 'lazy';
        img.alt = '';
        img.referrerPolicy = 'no-referrer';
        img.src = result.ThumbnailUrl;
        thumb.appendChild(img);
        const length = isPlaylist ? `${result.EntryCount || 0} videos` : formatDuration(result.DurationSeconds);
        if (length) {
            thumb.appendChild(el('span', 'ytm-length', length));
        }
        if (!isPlaylist) {
            thumb.appendChild(el('span', 'ytm-play', '▶'));
            thumb.addEventListener('click', () => play(result));
        } else {
            thumb.disabled = true;
        }
        root.appendChild(thumb);

        const body = el('div', 'ytm-card-body');
        body.appendChild(el('div', 'ytm-card-title', result.Title));
        body.appendChild(el('div', 'ytm-card-sub', isPlaylist ? `Playlist${result.Channel ? ' · ' + result.Channel : ''}` : (result.Channel || '')));

        const actions = el('div', 'ytm-card-actions');
        const button = el('button', 'raised emby-button');
        button.type = 'button';
        button.setAttribute('is', 'emby-button');
        if (isPlaylist) {
            button.textContent = result.InLibrary ? 'All in library ✓' : 'Download all';
            button.disabled = !!result.InLibrary;
            button.addEventListener('click', () => downloadAll(result, button));
        } else {
            setButtonState(button, result);
            buttonsByVideo.set(result.Id, { button: button, result: result });
            button.addEventListener('click', () => download(result, button));
        }
        actions.appendChild(button);
        body.appendChild(actions);
        root.appendChild(body);
        return root;
    }

    async function search(query, page) {
        if (searching) {
            return;
        }
        searching = true;
        showNotice('');
        if (page === 1) {
            grid.replaceChildren();
            buttonsByVideo.clear();
        }
        moreBox.hidden = true;
        setStatus(page === 1 ? 'Searching…' : 'Loading more…');
        try {
            const response = await api('GET', 'YtMusic/Search', { q: query, page: page });
            const fragment = document.createDocumentFragment();
            response.Results.forEach((result) => fragment.appendChild(card(result)));
            grid.appendChild(fragment);
            currentQuery = query;
            currentPage = page;
            moreBox.hidden = !response.HasMore;
            setStatus(grid.childElementCount === 0 ? 'No results.' : '');
        } catch (err) {
            setStatus('');
            showNotice(await errorMessage(err), true);
        } finally {
            searching = false;
        }
    }

    $('.ytm-search').addEventListener('submit', (e) => {
        e.preventDefault();
        const query = queryInput.value.trim();
        if (query) {
            search(query, 1);
        }
    });

    $('.ytm-more-button').addEventListener('click', () => search(currentQuery, currentPage + 1));

    // ---- Downloads --------------------------------------------------------

    function stateText(job) {
        switch (job.State) {
            case 'Queued': return 'Queued';
            case 'Downloading': return `Downloading… ${Math.round(job.Percent)}%`;
            case 'Processing': return 'Converting and tagging…';
            case 'Adding': return 'Adding to Jellyfin…';
            case 'Done':
                if (!job.FilePath) {
                    return 'In library';
                }
                return job.InJellyfin
                    ? `In Jellyfin · ${job.FilePath}`
                    : `Saved: ${job.FilePath} (Jellyfin will pick it up on its next scan)`;
            case 'Failed': return job.Error || 'Failed';
            default: return job.State;
        }
    }

    function renderJobs(jobs) {
        $('.ytm-empty').hidden = jobs.length > 0;
        const fragment = document.createDocumentFragment();
        jobs.forEach((job) => {
            const item = el('li', 'ytm-job' + (job.State === 'Failed' ? ' ytm-job-failed' : ''));
            const img = document.createElement('img');
            img.loading = 'lazy';
            img.alt = '';
            img.referrerPolicy = 'no-referrer';
            img.src = job.ThumbnailUrl;
            item.appendChild(img);
            const main = el('div', 'ytm-job-main');
            main.appendChild(el('div', 'ytm-job-title', job.Title));
            main.appendChild(el('div', 'ytm-job-state', stateText(job)));
            if (job.State === 'Downloading' || job.State === 'Processing' || job.State === 'Adding') {
                const bar = el('div', 'ytm-bar');
                const fill = el('span');
                fill.style.width = `${Math.min(100, Math.max(0, job.Percent))}%`;
                bar.appendChild(fill);
                main.appendChild(bar);
            }
            item.appendChild(main);
            if (job.State === 'Done' && job.FilePath) {
                const refresh = el('button', 'emby-button ytm-job-refresh', job.InJellyfin ? 'Refresh in Jellyfin' : 'Add to Jellyfin now');
                refresh.type = 'button';
                refresh.setAttribute('is', 'emby-button');
                refresh.addEventListener('click', () => refreshJob(job, refresh));
                item.appendChild(refresh);
            }
            fragment.appendChild(item);
        });
        jobsList.replaceChildren(fragment);
    }

    async function refreshJob(job, button) {
        button.disabled = true;
        button.textContent = 'Adding…';
        try {
            const updated = await api('POST', `YtMusic/Jobs/${job.Id}/Refresh`);
            showNotice(updated.InJellyfin
                ? `"${updated.Title}" is in Jellyfin.`
                : `Couldn't add "${updated.Title}" directly; is the library folder inside a Jellyfin Music library?`, !updated.InJellyfin);
        } catch (err) {
            showNotice(await errorMessage(err), true);
        }
        refreshJobs();
    }

    function updateCardButtons() {
        buttonsByVideo.forEach((entry) => setButtonState(entry.button, entry.result));
    }

    async function refreshJobs() {
        let jobs;
        try {
            jobs = await api('GET', 'YtMusic/Jobs');
        } catch (err) {
            showNotice(await errorMessage(err), true);
            return false;
        }
        // Jobs are newest first; keep the newest per video.
        jobsByVideo.clear();
        for (let i = jobs.length - 1; i >= 0; i--) {
            jobsByVideo.set(jobs[i].VideoId, jobs[i]);
        }
        const active = jobs.filter((j) => ACTIVE_STATES.includes(j.State)).length;
        badge.textContent = String(active);
        badge.hidden = active === 0;
        updateCardButtons();
        if (activeTab === 'downloads') {
            renderJobs(jobs);
        }
        return active > 0;
    }

    function startPolling() {
        if (pollTimer !== null) {
            return;
        }
        const tick = async () => {
            const keepGoing = await refreshJobs();
            pollTimer = (keepGoing || activeTab === 'downloads') ? setTimeout(tick, POLL_MS) : null;
        };
        pollTimer = setTimeout(tick, 0);
    }

    function stopPolling() {
        if (pollTimer !== null) {
            clearTimeout(pollTimer);
            pollTimer = null;
        }
    }

    view.querySelector('.ytm-tab[data-tab="downloads"]').addEventListener('click', startPolling);

    // ---- Settings ---------------------------------------------------------

    function healthLine(ok, text) {
        const line = el('div', '', `${ok ? '✓' : '✗'} ${text}`);
        line.style.color = ok ? '' : '#ff6b6b';
        return line;
    }

    async function loadHealth() {
        const box = $('.ytm-health');
        box.replaceChildren(el('div', '', 'Checking…'));
        try {
            const s = await api('GET', 'YtMusic/Status');
            const lines = [
                healthLine(!!s.YtDlpVersion, s.YtDlpVersion ? `yt-dlp ${s.YtDlpVersion}` : (s.YtDlpError || 'yt-dlp not found')),
                healthLine(s.LibraryExists && s.LibraryWritable, !s.LibraryPath ? 'No library folder set' : (!s.LibraryExists ? `Library folder doesn't exist: ${s.LibraryPath}` : (s.LibraryWritable ? `Library folder writable: ${s.LibraryPath}` : `Jellyfin can't write to ${s.LibraryPath}`))),
                el('div', '', s.HasCookies ? '• YouTube cookies saved' : '• No YouTube cookies (fine unless YouTube blocks the server)')
            ];
            box.replaceChildren(...lines);
            return s;
        } catch (err) {
            box.replaceChildren(healthLine(false, await errorMessage(err)));
            return null;
        }
    }

    async function loadSettings() {
        const form = $('.ytm-settings');
        try {
            const config = await ApiClient.getPluginConfiguration(PLUGIN_ID);
            form.querySelector('#ytmLibraryPath').value = config.LibraryPath || '';
            form.querySelector('#ytmAudioFormat').value = config.AudioFormat || 'Opus';
            form.querySelector('#ytmResultsPerPage').value = config.ResultsPerPage || 20;
            form.querySelector('#ytmYtDlpPath').value = config.YtDlpPath || 'yt-dlp';
        } catch (err) {
            showNotice(await errorMessage(err), true);
        }
        loadHealth();
    }

    $('.ytm-settings').addEventListener('submit', async (e) => {
        e.preventDefault();
        const form = e.currentTarget;
        try {
            const config = await ApiClient.getPluginConfiguration(PLUGIN_ID);
            config.LibraryPath = form.querySelector('#ytmLibraryPath').value.trim();
            config.AudioFormat = form.querySelector('#ytmAudioFormat').value;
            config.ResultsPerPage = parseInt(form.querySelector('#ytmResultsPerPage').value, 10) || 20;
            config.YtDlpPath = form.querySelector('#ytmYtDlpPath').value.trim() || 'yt-dlp';
            await ApiClient.updatePluginConfiguration(PLUGIN_ID, config);
            showNotice('Settings saved.');
            checkSetup();
            loadHealth();
        } catch (err) {
            showNotice(await errorMessage(err), true);
        }
    });

    $('.ytm-cookies').addEventListener('submit', async (e) => {
        e.preventDefault();
        const text = $('.ytm-cookies-text').value;
        try {
            await api('PUT', 'YtMusic/Cookies', undefined, { Cookies: text });
            $('.ytm-cookies-text').value = '';
            showNotice('Cookies saved.');
            loadHealth();
        } catch (err) {
            showNotice(await errorMessage(err), true);
        }
    });

    $('.ytm-cookies-delete').addEventListener('click', async () => {
        try {
            await api('DELETE', 'YtMusic/Cookies');
            showNotice('Cookies removed.');
            loadHealth();
        } catch (err) {
            showNotice(await errorMessage(err), true);
        }
    });

    async function checkSetup() {
        try {
            const config = await ApiClient.getPluginConfiguration(PLUGIN_ID);
            if (!config.LibraryPath) {
                showNotice('Set a library folder in the Settings tab before downloading.');
            }
        } catch {
            // Non-admins can't read the configuration; the API will say so on use.
        }
    }

    // ---- Lifecycle --------------------------------------------------------

    view.addEventListener('viewshow', () => {
        checkSetup();
        startPolling();
        if (!grid.childElementCount) {
            queryInput.focus();
        }
    });

    view.addEventListener('viewhide', () => {
        stopPolling();
        // Stop playback when leaving the page.
        closePlayer();
    });
}
