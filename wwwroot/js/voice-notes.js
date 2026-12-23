// Voice notes on activity issues (alter_33). Tap the mic to start, tap again to stop; a note stops by itself at 2:00.
// A short beep (and a vibration where the phone has one) marks the start; two beeps at 1:45 warn that 15 seconds are left
// (the ring turns red); one beep when it stops. Notes shorter than 2 seconds are thrown away.
// A note waits in IndexedDB until the server confirms it, and is sent again (with growing pauses) when the network drops,
// also after the page is reloaded. No sound files and no libraries are used.

const MAX_SECONDS = 120;
const WARN_AT = 105;
const MIN_SECONDS = 2;
const DB_NAME = "erb-voice";
const STORE = "queue";

// ------------------------------------------------------------------ sounds
let audioCtx = null;
function ctx() {
    if (!audioCtx) audioCtx = new (window.AudioContext || window.webkitAudioContext)();
    if (audioCtx.state === "suspended") audioCtx.resume();
    return audioCtx;
}
function beep(times = 1, freq = 880) {
    try {
        const c = ctx();
        for (let i = 0; i < times; i++) {
            const t = c.currentTime + i * 0.22;
            const o = c.createOscillator(), g = c.createGain();
            o.type = "sine"; o.frequency.value = freq;
            g.gain.setValueAtTime(0.0001, t);
            g.gain.exponentialRampToValueAtTime(0.35, t + 0.01);
            g.gain.exponentialRampToValueAtTime(0.0001, t + 0.15);
            o.connect(g).connect(c.destination);
            o.start(t); o.stop(t + 0.16);
        }
    } catch { /* no sound on this browser */ }
}
function buzz(pattern) { try { if (navigator.vibrate) navigator.vibrate(pattern); } catch { } }

// ------------------------------------------------------------------ the queue (IndexedDB)
function openDb() {
    return new Promise((resolve, reject) => {
        const r = indexedDB.open(DB_NAME, 1);
        r.onupgradeneeded = () => r.result.createObjectStore(STORE, { keyPath: "id" });
        r.onsuccess = () => resolve(r.result);
        r.onerror = () => reject(r.error);
    });
}
async function store(mode, work) {
    const db = await openDb();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(STORE, mode);
        const result = work(tx.objectStore(STORE));
        tx.oncomplete = () => { db.close(); resolve(result && "result" in result ? result.result : undefined); };
        tx.onerror = () => { db.close(); reject(tx.error); };
    });
}
const putItem = item => store("readwrite", s => s.put(item));
const deleteItem = id => store("readwrite", s => s.delete(id));
const allItems = () => store("readonly", s => s.getAll());

const listeners = new Set();   // the widgets on the page: told when the queue changes
const sending = new Set();
const timers = new Map();

function notify(issueId, text, kind) { for (const l of listeners) l(issueId, text, kind); }

async function sendItem(item) {
    if (sending.has(item.id)) return;
    sending.add(item.id);
    notify(item.issueId, "Sending…", "busy");
    try {
        const form = new FormData();
        form.append("audio", item.blob, "voice" + (item.type.includes("mp4") ? ".m4a" : item.type.includes("ogg") ? ".ogg" : ".webm"));
        form.append("type", item.type);
        form.append("seconds", String(item.seconds));
        form.append("text", item.text || "");
        form.append("clientId", item.id);
        form.append("onIssue", item.onIssue ? "1" : "0");
        const r = await fetch(item.url || `/issues/${item.issueId}/voice`, { method: "POST", body: form, headers: { "X-Erb-Voice": "1" }, credentials: "same-origin" });
        if (r.ok) {
            await deleteItem(item.id);
            notify(item.issueId, "", "sent");
            return;
        }
        if (r.status >= 400 && r.status < 500 && r.status !== 408 && r.status !== 429) {
            // refused (too long, not allowed, …): sending again would not help
            let msg = "The voice note was refused.";
            try { msg = (await r.json()).error || msg; } catch { }
            await deleteItem(item.id);
            notify(item.issueId, msg, "error");
            return;
        }
        throw new Error("server " + r.status);
    } catch {
        item.tries = (item.tries || 0) + 1;
        const wait = Math.min(60, 2 * Math.pow(2, item.tries - 1));
        try { await putItem(item); } catch { }
        notify(item.issueId, `Not sent: will retry in ${wait} s`, "retry");
        clearTimeout(timers.get(item.id));
        timers.set(item.id, setTimeout(() => { timers.delete(item.id); sendItem(item); }, wait * 1000));
    } finally {
        sending.delete(item.id);
    }
}

/** Sends every waiting note (on page load, when the network comes back, after a new note). */
export async function flush() {
    try {
        for (const item of await allItems()) if (!timers.has(item.id)) sendItem(item);
    } catch { /* IndexedDB is not available (private mode on some phones) */ }
}
window.addEventListener("online", () => { for (const [id, t] of timers) { clearTimeout(t); timers.delete(id); } flush(); });

export async function pendingCount(issueId) {
    try { return (await allItems()).filter(i => i.issueId === issueId).length; } catch { return 0; }
}

// ------------------------------------------------------------------ microphone
export function micStatus() {
    if (!window.isSecureContext) return "https";
    if (window.__voiceFakeMic) return "ok";   // tests only: a generated tone instead of the microphone
    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia || !window.MediaRecorder) return "unsupported";
    return "ok";
}
async function microphone() {
    if (window.__voiceFakeMic) {
        const c = ctx(), o = c.createOscillator(), d = c.createMediaStreamDestination();
        o.frequency.value = 440; o.connect(d); o.start();
        d.stream.__stop = () => o.stop();
        return d.stream;
    }
    return navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true } });
}
function chooseType() {
    const options = ["audio/webm;codecs=opus", "audio/mp4", "audio/ogg;codecs=opus", "audio/webm"];
    for (const t of options) if (window.MediaRecorder && MediaRecorder.isTypeSupported && MediaRecorder.isTypeSupported(t)) return t;
    return "";
}
const fmt = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;

// ------------------------------------------------------------------ the recorder widget
/**
 * Builds the recorder inside `el`. options: { issueId, onIssue (the raise page: the note waits for takePending), placeholder,
 * postUrl (alter_40: requests to main office pass a negative issueId and "/main-office-requests/{id}/voice") }.
 * `dotnet` (optional) gets VoiceSent() when a note of this issue reached the server, and VoiceState(bool) when a note is ready.
 */
export function mount(el, options, dotnet) {
    const o = Object.assign({ issueId: 0, onIssue: false, placeholder: "Text with the voice note (optional)" }, options || {});
    el.classList.add("vn");
    el.innerHTML = `
      <div class="vn-row">
        <button type="button" class="vn-mic" aria-label="Record a voice note (at most 2 minutes)" title="Record a voice note (at most 2 minutes)">
          <svg class="vn-ring" viewBox="0 0 44 44" aria-hidden="true"><circle class="vn-track" cx="22" cy="22" r="20"/><circle class="vn-arc" cx="22" cy="22" r="20"/></svg>
          <svg class="vn-icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 14a3 3 0 0 0 3-3V5a3 3 0 0 0-6 0v6a3 3 0 0 0 3 3Zm5-3a5 5 0 0 1-10 0H5a7 7 0 0 0 6 6.92V21h2v-3.08A7 7 0 0 0 19 11h-2Z"/></svg>
        </button>
        <span class="vn-time" aria-live="polite"></span>
        <span class="vn-msg" role="status" aria-live="polite"></span>
      </div>
      <div class="vn-review" hidden>
        <audio class="vn-preview" controls preload="metadata"></audio>
        <input class="vn-text" type="text" maxlength="300" />
        <div class="vn-actions">
          <button type="button" class="vn-btn vn-again">Record again</button>
          <button type="button" class="vn-btn vn-delete">Delete</button>
          <button type="button" class="vn-btn vn-send primary">Send</button>
        </div>
      </div>`;
    const $ = s => el.querySelector(s);
    const mic = $(".vn-mic"), time = $(".vn-time"), msg = $(".vn-msg"), review = $(".vn-review"), preview = $(".vn-preview"),
        text = $(".vn-text"), arc = $(".vn-arc");
    text.placeholder = o.placeholder;
    if (o.onIssue) $(".vn-send").hidden = true;   // sent with the issue when it is raised
    const circumference = 2 * Math.PI * 20;
    arc.style.strokeDasharray = String(circumference);
    arc.style.strokeDashoffset = "0";

    const state = { recorder: null, stream: null, chunks: [], started: 0, timer: null, clip: null, warned: false };
    el.__voice = state;

    const status = micStatus();
    if (status !== "ok") {
        mic.hidden = true;
        msg.textContent = "Microphone needs HTTPS and permission.";
        msg.className = "vn-msg warn";
    }

    function show(t, kind) { msg.textContent = t || ""; msg.className = "vn-msg" + (kind ? " " + kind : ""); }
    function ring(left) {
        arc.style.strokeDashoffset = String(circumference * (1 - left / MAX_SECONDS));
        time.textContent = fmt(left);
    }
    function clearClip() {
        if (state.clip?.url) URL.revokeObjectURL(state.clip.url);
        state.clip = null;
        review.hidden = true;
        preview.removeAttribute("src");
        text.value = "";
        time.textContent = "";
        dotnet?.invokeMethodAsync("VoiceState", false);
    }
    async function start() {
        clearClip();
        show("");
        try { state.stream = await microphone(); }
        catch (e) {
            mic.hidden = true;
            show("Microphone needs HTTPS and permission.", "warn");
            return;
        }
        const type = chooseType();
        try { state.recorder = new MediaRecorder(state.stream, type ? { mimeType: type, audioBitsPerSecond: 32000 } : { audioBitsPerSecond: 32000 }); }
        catch { state.recorder = new MediaRecorder(state.stream); }
        state.chunks = [];
        state.warned = false;
        state.recorder.ondataavailable = e => { if (e.data && e.data.size) state.chunks.push(e.data); };
        state.recorder.onstop = finish;
        beep(1); buzz(60);
        state.started = performance.now();
        state.recorder.start(1000);
        el.classList.add("recording");
        mic.setAttribute("aria-label", "Stop recording");
        mic.title = "Stop recording";
        ring(MAX_SECONDS);
        state.timer = setInterval(() => {
            const used = (performance.now() - state.started) / 1000;
            const left = Math.max(0, MAX_SECONDS - used);
            ring(Math.ceil(left));
            if (!state.warned && used >= WARN_AT) {
                state.warned = true;
                el.classList.add("ending");
                beep(2, 1100); buzz([120, 80, 120]);
            }
            if (used >= MAX_SECONDS) stop(true);
        }, 200);
    }
    function stop(auto) {
        if (!state.recorder || state.recorder.state === "inactive") return;
        clearInterval(state.timer);
        state.seconds = Math.min(MAX_SECONDS, (performance.now() - state.started) / 1000);
        state.auto = !!auto;
        state.recorder.stop();
        try { state.stream.getTracks().forEach(t => t.stop()); state.stream.__stop?.(); } catch { }
        beep(1, auto ? 660 : 880); buzz(60);
    }
    function finish() {
        el.classList.remove("recording", "ending");
        mic.setAttribute("aria-label", "Record a voice note (at most 2 minutes)");
        mic.title = "Record a voice note (at most 2 minutes)";
        arc.style.strokeDashoffset = "0";
        const seconds = state.seconds || 0;
        if (seconds < MIN_SECONDS) {
            time.textContent = "";
            show("Too short (under 2 seconds): not kept.", "warn");
            return;
        }
        const type = (state.recorder.mimeType || state.chunks[0]?.type || "audio/webm");
        const blob = new Blob(state.chunks, { type });
        state.clip = { blob, type, seconds: Math.round(seconds * 10) / 10, url: URL.createObjectURL(blob) };
        preview.src = state.clip.url;
        review.hidden = false;
        time.textContent = fmt(Math.round(seconds));
        show(state.auto ? "Stopped at 2:00." : "");
        dotnet?.invokeMethodAsync("VoiceState", true);
    }
    async function queue(issueId, onIssue) {
        const c = state.clip;
        if (!c) return false;
        const item = {
            id: (crypto.randomUUID ? crypto.randomUUID() : String(Date.now()) + Math.random().toString(16).slice(2)),
            issueId, blob: c.blob, type: c.type, seconds: c.seconds, text: text.value.trim(), onIssue: !!onIssue, created: Date.now(),
            url: o.postUrl ? o.postUrl.replace("{id}", String(Math.abs(issueId))) : null
        };
        try { await putItem(item); } catch { /* no IndexedDB: still try to send it once */ }
        clearClip();
        sendItem(item);
        return true;
    }

    mic.addEventListener("click", () => {
        if (state.recorder && state.recorder.state === "recording") stop(false); else start();
    });
    $(".vn-again").addEventListener("click", () => start());
    $(".vn-delete").addEventListener("click", () => { clearClip(); show("Deleted."); });
    $(".vn-send").addEventListener("click", () => queue(o.issueId, false));
    state.queue = queue;

    const listener = async (issueId, t, kind) => {
        if (issueId !== o.issueId || !o.issueId) return;
        if (kind === "sent") {
            const left = await pendingCount(o.issueId);
            show(left ? `${left} voice note(s) waiting to send` : "Voice note sent.", left ? "busy" : "ok");
            dotnet?.invokeMethodAsync("VoiceSent");
        } else show(t, kind);
    };
    listeners.add(listener);
    state.dispose = () => { listeners.delete(listener); clearInterval(state.timer); try { state.stream?.getTracks().forEach(t => t.stop()); } catch { } };
    if (o.issueId) pendingCount(o.issueId).then(n => { if (n) show(`${n} voice note(s) waiting to send: sending again…`, "busy"); });
    flush();
}

/** The raise page: after the issue is saved, the recorded note is queued for it. Returns true when there was one. */
export async function takePending(el, issueId) {
    return el?.__voice?.queue ? el.__voice.queue(issueId, true) : false;
}

export function unmount(el) { el?.__voice?.dispose?.(); }

// ------------------------------------------------------------------ players: speed buttons and "listened"
const reported = new Set();
document.addEventListener("click", e => {
    const b = e.target.closest?.("[data-voice-rate]");
    if (!b) return;
    const box = b.closest(".vn-player");
    const audio = box?.querySelector("audio");
    if (!audio) return;
    audio.playbackRate = parseFloat(b.dataset.voiceRate);
    box.querySelectorAll("[data-voice-rate]").forEach(x => x.classList.toggle("on", x === b));
});
document.addEventListener("timeupdate", e => {
    const a = e.target;
    if (!(a instanceof HTMLAudioElement) || !a.dataset.voiceId || a.dataset.mine === "1") return;
    const id = a.dataset.voiceId;
    const length = isFinite(a.duration) && a.duration > 0 ? a.duration : parseFloat(a.dataset.seconds || "0");
    if (!length || reported.has(id) || a.currentTime < length / 2) return;
    reported.add(id);
    fetch(`/issue-voice/${id}/listened`, { method: "POST", headers: { "X-Erb-Voice": "1" }, credentials: "same-origin" })
        .catch(() => reported.delete(id));
}, true);
