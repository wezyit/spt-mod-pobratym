// The armory's workbench: its sounds, all real recordings that the panel carries (nothing is synthesised),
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

// Real recordings, in the panel's Suoni folder (licenses in licenze/): suoni/indice.json says which piece of which file is each sound,
// as { name: [{ file, from, seconds, volume }] }, with more than one take where there are. Read and decoded when the panel opens, so that the first click is not late.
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
            sample(name);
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
        const stroke = () => {
            try {
                sample('lima');
            } catch {
                stopRasp();
            }
        };
        stroke();
        rasp = setInterval(stroke, 360);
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

list();
