// The armory's workbench: its sounds, real recordings where the panel has them and otherwise made with the browser's own synthesiser,
// and the sparks drawn over the 3D view while a weapon is being repaired.
const KEY = 'pobratym.banco.suoni';
let audio = null, rasp = null;

function context() {
    audio ??= new (window.AudioContext || window.webkitAudioContext)();
    if (audio.state === 'suspended') {
        audio.resume();
    }
    return audio;
}

function noise(seconds) {
    const ctx = context(), buffer = ctx.createBuffer(1, Math.ceil(ctx.sampleRate * seconds), ctx.sampleRate), data = buffer.getChannelData(0);
    for (let i = 0; i < data.length; i++) {
        data[i] = Math.random() * 2 - 1;
    }
    return buffer;
}

/** A burst of filtered noise: the body of every click and scrape. */
function burst(at, seconds, frequency, sharpness, volume, kind = 'bandpass') {
    const ctx = context(), source = ctx.createBufferSource(), filter = ctx.createBiquadFilter(), gain = ctx.createGain();
    source.buffer = noise(seconds);
    filter.type = kind;
    filter.frequency.value = frequency;
    filter.Q.value = sharpness;
    gain.gain.setValueAtTime(volume, at);
    gain.gain.exponentialRampToValueAtTime(0.0008, at + seconds);
    source.connect(filter).connect(gain).connect(ctx.destination);
    source.start(at);
    return source;
}

/** A short ringing tone: metal on metal. */
function ring(at, frequency, seconds, volume) {
    const ctx = context(), tone = ctx.createOscillator(), gain = ctx.createGain();
    tone.type = 'triangle';
    tone.frequency.setValueAtTime(frequency, at);
    tone.frequency.exponentialRampToValueAtTime(frequency * 0.82, at + seconds);
    gain.gain.setValueAtTime(volume, at);
    gain.gain.exponentialRampToValueAtTime(0.0008, at + seconds);
    tone.connect(gain).connect(ctx.destination);
    tone.start(at);
    tone.stop(at + seconds);
}

// Real recordings, in the panel's Suoni folder (licenses in licenze/): suoni/indice.json says which piece of which file is each sound,
// as { name: [{ file, from, seconds, volume }] }, with more than one take where there are. Read once, at the first sound.
const takes = {}, files = new Map();
let listed = null;

function list() {
    listed ??= fetch('/suoni/indice.json').then(answer => answer.ok ? answer.json() : {}).then(index => {
        Object.assign(takes, index);
        // Decoded ahead, so that the first click is not late
        for (const file of new Set(Object.values(index).flat().map(take => take.file))) {
            recording(file);
        }
    }).catch(() => { });
    return listed;
}

function recording(file) {
    if (!files.has(file)) {
        const entry = { buffer: null };
        files.set(file, entry);
        fetch('/suoni/' + encodeURIComponent(file)).then(answer => answer.arrayBuffer()).then(data => context().decodeAudioData(data)).then(buffer => { entry.buffer = buffer; }).catch(() => { });
    }
    return files.get(file).buffer;
}

/** Plays a take of a sound and says whether there was one ready. */
function sample(name) {
    list();
    const all = takes[name];
    if (!all?.length) {
        return false;
    }
    const take = all[Math.floor(Math.random() * all.length)], buffer = recording(take.file);
    if (!buffer) {
        return false;
    }
    const ctx = context(), source = ctx.createBufferSource(), gain = ctx.createGain();
    source.buffer = buffer;
    // Never twice quite the same
    source.playbackRate.value = 0.96 + Math.random() * 0.08;
    gain.gain.value = take.volume ?? 1;
    source.connect(gain).connect(ctx.destination);
    source.start(ctx.currentTime + 0.01, take.from ?? 0, take.seconds ?? buffer.duration);
    return true;
}

const sounds = {
    // A part slides along its rail and locks
    aggancia(t) { burst(t, 0.16, 900, 0.8, 0.10); burst(t + 0.15, 0.05, 2600, 3, 0.5); ring(t + 0.15, 1900, 0.09, 0.10); },
    sgancia(t) { burst(t, 0.04, 1700, 3, 0.4); burst(t + 0.05, 0.2, 700, 0.8, 0.10); },
    // Charging handle back and home
    arma(t) { burst(t, 0.13, 1100, 1.2, 0.25); burst(t + 0.14, 0.05, 2000, 3, 0.45); burst(t + 0.3, 0.07, 3000, 2.5, 0.6); ring(t + 0.3, 1400, 0.12, 0.12); },
    scatta(t) { burst(t, 0.035, 3400, 4, 0.55); ring(t, 2300, 0.05, 0.08); },
    vuoto(t) { burst(t, 0.03, 1500, 2, 0.25); },
    no(t) { ring(t, 220, 0.16, 0.14); ring(t + 0.02, 233, 0.16, 0.10); },
    // The press: the ram goes home with a thud, the dies bite
    pressa(t) { burst(t, 0.09, 260, 0.9, 0.5, 'lowpass'); burst(t + 0.01, 0.05, 1800, 2.5, 0.22); ring(t + 0.02, 520, 0.08, 0.06); },
    // A finished round drops on the others
    cade(t) { ring(t, 3100 + Math.random() * 700, 0.07, 0.06); burst(t, 0.03, 4200, 5, 0.12); },
    fatto(t) { burst(t, 0.3, 500, 0.6, 0.08, 'lowpass'); ring(t + 0.25, 1320, 0.25, 0.08); ring(t + 0.33, 1760, 0.35, 0.07); },
};

function stopRasp() {
    clearInterval(rasp);
    rasp = null;
}

window.pobratymBanco = {
    on() {
        return localStorage.getItem(KEY) !== 'no';
    },

    set(on) {
        localStorage.setItem(KEY, on ? 'si' : 'no');
        if (!on) {
            stopRasp();
        }
    },

    play(name) {
        if (!this.on()) {
            return;
        }
        try {
            // A real recording when there is one for this sound, otherwise the synthesiser's
            if (!sample(name) && sounds[name]) {
                sounds[name](context().currentTime + 0.01);
            }
        } catch {
            // No sound card, or the browser refuses: the bench works without
        }
    },

    /** The file going back and forth, until stopped or for so many seconds. */
    rasp(seconds) {
        stopRasp();
        if (!this.on()) {
            return;
        }
        let forth = true;
        const stroke = () => {
            try {
                if (sample('lima')) {
                    return;
                }
                burst(context().currentTime + 0.01, 0.24, forth ? 2400 : 1700, 1.4, 0.16);
            } catch {
                stopRasp();
            }
            forth = !forth;
        };
        stroke();
        rasp = setInterval(stroke, 330);
        setTimeout(stopRasp, seconds * 1000);
    },

    stop: stopRasp,

    /** Sparks over an element for so many seconds: at a point of it, in CSS pixels, or in its middle. */
    sparks(host, seconds, point) {
        if (!host) {
            return;
        }
        host.querySelector(':scope > canvas.pob-sparks')?.remove();
        const canvas = document.createElement('canvas'), box = host.getBoundingClientRect();
        canvas.className = 'pob-sparks';
        canvas.width = box.width;
        canvas.height = box.height;
        host.append(canvas);
        const pen = canvas.getContext('2d'), until = performance.now() + seconds * 1000, live = [];
        let last = performance.now(), where = point ?? { x: box.width / 2, y: box.height / 2 }, moved = 0;
        const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
        const frame = now => {
            const dt = Math.min(0.05, (now - last) / 1000);
            last = now;
            if (!canvas.isConnected) {
                return;
            }
            pen.clearRect(0, 0, canvas.width, canvas.height);
            if (now < until && !still) {
                // The file moves along the weapon
                moved += dt;
                const x = where.x + Math.sin(moved * 9.5) * Math.min(120, box.width * 0.12);
                for (let i = 0; i < 4; i++) {
                    const angle = -Math.PI / 2 + (Math.random() - 0.5) * 2.2, speed = 140 + Math.random() * 320;
                    live.push({ x, y: where.y, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed, life: 0.25 + Math.random() * 0.4 });
                }
                pen.fillStyle = 'rgba(243, 231, 190, 0.9)';
                pen.beginPath();
                pen.arc(x, where.y, 4, 0, Math.PI * 2);
                pen.fill();
            }
            for (let i = live.length - 1; i >= 0; i--) {
                const s = live[i];
                s.life -= dt;
                if (s.life <= 0) {
                    live.splice(i, 1);
                    continue;
                }
                s.vy += 900 * dt;
                pen.strokeStyle = `rgba(232, 217, 168, ${Math.min(1, s.life * 3)})`;
                pen.lineWidth = 1.5;
                pen.beginPath();
                pen.moveTo(s.x, s.y);
                s.x += s.vx * dt;
                s.y += s.vy * dt;
                pen.lineTo(s.x, s.y);
                pen.stroke();
            }
            if (now < until || live.length > 0) {
                requestAnimationFrame(frame);
            } else {
                canvas.remove();
            }
        };
        requestAnimationFrame(frame);
    },
};
