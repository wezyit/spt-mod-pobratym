// What the squad page asks of the 3D preview: one viewer per canvas, a click that names the item, the buttons, the mugshot.
const viewers = new WeakMap();

async function viewerOf(canvas) {
    let state = viewers.get(canvas);
    if (!state) {
        const { Viewer } = await import('/3d/viewer.js');
        state = { viewer: new Viewer(canvas, { bottom: 80 }), down: null, owner: null, showing: null };
        viewers.set(canvas, state);
        canvas.addEventListener('pointerdown', e => { state.down = [e.clientX, e.clientY]; });
        canvas.addEventListener('pointerup', e => {
            // A drag turns the model: only a still click chooses
            const still = state.down && Math.hypot(e.clientX - state.down[0], e.clientY - state.down[1]) < 5;
            state.down = null;
            if (still && e.button === 0) {
                const id = state.viewer.pick(e);
                if (id !== null && id !== undefined) {
                    state.owner?.invokeMethodAsync('Picked', String(id));
                }
            }
        });
    }
    return state;
}

window.pobratym3d = {
    /** Draws and returns what could not be drawn, one sentence each. */
    async show(canvas, data, owner) {
        const state = await viewerOf(canvas);
        state.owner = owner;
        const shown = state.viewer.show(data);
        // The photo waits for this, whether it works or not
        state.showing = shown.catch(() => null);
        const problems = await shown;
        return problems.map(p => `${p.model}: ${p.reason}`);
    },

    look(canvas, turnBy, zoomBy) {
        viewers.get(canvas)?.viewer.step(turnBy, zoomBy);
    },

    /** The head and shoulders as a JPEG data URL, or null when no person is drawn. Waits for what is still loading. */
    async photo(canvas) {
        const state = viewers.get(canvas);
        await state?.showing;
        return state?.viewer.photo() ?? null;
    },

    dispose(canvas) {
        viewers.get(canvas)?.viewer.dispose();
        viewers.delete(canvas);
    },
};

/** For "Copia codice": false when the browser refuses. */
window.pobratymCopy = async text => {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
};

// "Schermo intero": straight from the click, because browsers refuse it when it comes a moment later
document.addEventListener('click', e => {
    if (e.target.closest?.('[data-schermo-intero]')) {
        if (document.fullscreenElement) {
            document.exitFullscreen();
        } else {
            document.documentElement.requestFullscreen().catch(() => { });
        }
    }
});
