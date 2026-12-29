// What the squad page asks of the 3D preview: one viewer per canvas, a click that names the item, the buttons, the mugshot.
const viewers = new WeakMap();

async function viewerOf(canvas) {
    let state = viewers.get(canvas);
    if (!state) {
        const { Viewer } = await import('/3d/viewer.js');
        state = { viewer: new Viewer(canvas), turn: 0, zoom: 1, down: null, owner: null };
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
        const problems = await state.viewer.show(data);
        return problems.map(p => `${p.model}: ${p.reason}`);
    },

    look(canvas, turnBy, zoomBy) {
        const state = viewers.get(canvas);
        if (state) {
            state.turn = (state.turn + turnBy) % 360;
            state.zoom = Math.min(4, Math.max(0.5, state.zoom * zoomBy));
            state.viewer.look(state.turn, 5, state.zoom);
        }
    },

    /** The head and shoulders as a picture, from the front. */
    photo(canvas) {
        const state = viewers.get(canvas);
        if (!state) {
            return null;
        }
        state.turn = 0;
        state.zoom = 1;
        state.viewer.look(0, 5, 1);
        // Our frame runs right after the viewer's own, while what it drew is still there
        return new Promise(done => requestAnimationFrame(() => {
            const h = canvas.height, w = canvas.width, side = h * 0.3, shot = document.createElement('canvas');
            shot.width = 400;
            shot.height = 500;
            const pen = shot.getContext('2d');
            pen.fillStyle = '#1A1A17';
            pen.fillRect(0, 0, 400, 500);
            pen.drawImage(canvas, w / 2 - side / 2, h * 0.03, side, side * 1.25, 0, 0, 400, 500);
            done(shot.toDataURL('image/jpeg', 0.9));
        }));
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
