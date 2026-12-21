(() => {
    const $ = (id) => document.getElementById(id);

    async function api(path, options) {
        const res = await fetch('/api/fieldmax/' + path, options);
        if (!res.ok) throw new Error('HTTP ' + res.status);
        return res.json();
    }

    const post = (path, body) =>
        api(path, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body),
        });

    function log(msg) { $('log').textContent = msg; }
    function set(id, value) { const el = $(id); if (el) el.textContent = value; }

    function fmtNum(v) {
        if (v == null) return '—';
        return Number(v).toLocaleString(undefined, { maximumSignificantDigits: 6 });
    }

    function markerText(r) {
        if (r.overrange) return 'OL';
        if (r.dropped) return 'dropped';
        if (r.attention) return 'attention';
        return 'marker';
    }

    function renderReadout(r) {
        const readout = $('powerReadout');
        if (r) {
            readout.textContent = r.marker ? markerText(r) : fmtNum(r.value);
            readout.className = 'readout' + (r.marker ? ' marker' : '');
            set('readMeta', r.marker ? `raw ${r.raw}` : `raw ${r.raw}${r.period ? ' · period ' + r.period : ''}`);
        } else {
            readout.textContent = '—';
            readout.className = 'readout';
            set('readMeta', 'no reading yet — press “Read data”');
        }
    }

    // --- connection / button state ---
    let connected = false;

    function applyButtons(isConnected) {
        connected = isConnected;
        $('btnConnect').disabled = isConnected;
        $('btnDisconnect').disabled = !isConnected;
        $('btnRead').disabled = !isConnected;
        $('btnZero').disabled = !isConnected;
        $('btnSetWl').disabled = !isConnected;
        $('btnReadWl').disabled = !isConnected;
        updatePollUi();
    }

    // --- power polling ---
    let pollTimer = null;
    let pollingOn = false;

    function updatePollUi() {
        const btn = $('btnPoll');
        btn.textContent = pollingOn ? 'Disable polling' : 'Enable polling';
        btn.disabled = !connected;
    }

    async function fetchReading() {
        try {
            const d = await api('reading');
            renderReadout(d.reading);
            const t = d.reading && d.readingUtc ? new Date(d.readingUtc) : null;
            if (t && !isNaN(t) && t.getUTCFullYear() > 1) set('pollUpdated', t.toLocaleTimeString());
        } catch (e) { /* polling refresh is best effort */ }
    }

    function startPollTimer(periodMs) {
        stopPollTimer();
        pollTimer = setInterval(fetchReading, Math.max(100, periodMs || 500));
        fetchReading();
    }

    function stopPollTimer() {
        if (pollTimer) { clearInterval(pollTimer); pollTimer = null; }
    }

    async function setPolling(enabled) {
        const periodMs = parseInt($('pollPeriodMs').value, 10) || 500;
        $('btnPoll').disabled = true;
        try {
            const res = await post('polling', { enabled, periodMs });
            log(res.message || '');
            pollingOn = !!res.isPolling;
            if (pollingOn) startPollTimer(res.periodMs || periodMs); else stopPollTimer();
        } catch (e) {
            log('Polling failed: ' + e.message);
        }
        updatePollUi();
    }

    // Reconcile the polling UI with server state (e.g. after a disconnect stops polling).
    function syncPolling(s) {
        pollingOn = !!s.isPolling;
        updatePollUi();
        if (pollingOn && !pollTimer) startPollTimer(s.pollingPeriodMs);
        if (!pollingOn && pollTimer) stopPollTimer();
    }

    // --- actions ---
    async function loadDevices() {
        try {
            const devices = await api('devices');
            const sel = $('deviceSelect');
            const prev = sel.value;
            sel.innerHTML = '';
            for (const d of devices) {
                const opt = document.createElement('option');
                opt.value = d.id;
                opt.textContent = d.description;
                sel.appendChild(opt);
            }
            if (prev && Array.from(sel.options).some((o) => o.value === prev)) sel.value = prev;
            log(`Detected ${devices.length} device(s).`);
        } catch (e) {
            log('Detect failed: ' + e.message);
        }
    }

    async function refreshStatus() {
        try {
            const s = await api('status');

            const badge = $('connBadge');
            badge.textContent = s.connected ? 'Connected' : 'Disconnected';
            badge.className = 'badge ' + (s.connected ? 'ok' : 'off');
            set('deviceLabel', s.device || '—');
            applyButtons(s.connected);

            const st = s.state;
            set('meterType', st ? st.meterType : '—');
            set('probe', st ? `${st.probe} (#${st.probeCode})` : '—');
            set('wavelength', st ? `${st.wavelength} nm` : '—');
            set('mode', st ? st.measurementMode : '—');
            set('range', st ? `${fmtNum(st.range)} (${fmtNum(st.minRange)}..${fmtNum(st.maxRange)})` : '—');
            set('powerState', st ? (st.powerState ? 'ON' : 'OFF') : '—');
            set('autoRange', st ? (st.autoRanging ? 'on' : 'off') : '—');
            set('averaging', st ? (st.averaging ? 'on' : 'off') : '—');

            renderReadout(s.lastReading);
            syncPolling(s);

            if (s.error) log('⚠ ' + s.error);
        } catch (e) {
            log('Status failed: ' + e.message);
        }
    }

    async function connect() {
        const id = $('deviceSelect').value;
        if (!id) { log('Select a device first.'); return; }
        $('btnConnect').disabled = true;
        try {
            const res = await post('connect', { deviceId: id });
            log(res.message || '');
        } catch (e) {
            log('Connect failed: ' + e.message);
        }
        await refreshStatus();
        if (connected) await readWavelength();   // populate the wavelength readout on connect
    }

    async function run(path) {
        try {
            const res = await post(path);
            log(res.message || '');
        } catch (e) {
            log(`${path} failed: ${e.message}`);
        }
        await refreshStatus();
    }

    // --- wavelength set / read ---
    async function setWavelength() {
        const nm = parseInt($('wlInput').value, 10);
        if (!nm) { log('Enter a wavelength (nm).'); return; }
        try {
            const res = await post('set-wavelength', { nm });
            log(res.message || '');
            if (res.wavelength) { set('wlReadout', res.wavelength + ' nm'); $('wlInput').value = res.wavelength; }
        } catch (e) {
            log('Set wavelength failed: ' + e.message);
        }
        await refreshStatus();
    }

    async function readWavelength() {
        try {
            const res = await api('read-wavelength');
            log(res.message || '');
            if (res.wavelength) { set('wlReadout', res.wavelength + ' nm'); $('wlInput').value = res.wavelength; }
        } catch (e) {
            log('Read wavelength failed: ' + e.message);
        }
    }

    $('btnDetect').addEventListener('click', loadDevices);
    $('btnConnect').addEventListener('click', connect);
    $('btnDisconnect').addEventListener('click', () => run('disconnect'));
    $('btnRead').addEventListener('click', () => run('read'));
    $('btnZero').addEventListener('click', () => run('zero'));
    $('btnSetWl').addEventListener('click', setWavelength);
    $('btnReadWl').addEventListener('click', readWavelength);
    $('btnPoll').addEventListener('click', () => setPolling(!pollingOn));
    $('pollPeriodMs').addEventListener('change', () => { if (pollingOn) setPolling(true); });

    loadDevices();
    refreshStatus();
})();