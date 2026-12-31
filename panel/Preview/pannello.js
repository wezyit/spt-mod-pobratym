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
        if (data.look && !state.looked) {
            // Only the first time: afterwards the view is where the person left it
            state.looked = true;
            state.viewer.look(...data.look);
        }
        if (data.plates) {
            state.viewer.through(!!data.through);
            state.viewer.mark(data.marked);
            state.viewer.plates(data.platesOut ?? {}, 0);
        }
        if (data.away) {
            // Before the first picture: a part that is about to slide in is never seen in its seat
            state.viewer.apart(data.away, 0);
        }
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

    /** The workbench: parts off their mounts, { id: 0..1 }. Waits for what is still loading. */
    async apart(canvas, amounts, ms) {
        const state = viewers.get(canvas);
        await state?.showing;
        await state?.viewer.apart(amounts ?? {}, ms ?? 320);
    },

    /** The vest's bench: plates out of their pockets, { id: 0..1 }. Waits for what is still loading. */
    async plates(canvas, amounts, ms) {
        const state = viewers.get(canvas);
        await state?.showing;
        await state?.viewer.plates(amounts ?? {}, ms ?? 700);
    },

    /** A vest as of glass, and one cell of its pouches lit up. */
    through(canvas, clear, marked) {
        viewers.get(canvas)?.viewer.through(clear);
        viewers.get(canvas)?.viewer.mark(marked);
    },

    /**
     * Numbered dots on the places of a model, each with a line to its button, which has data-pin with the same id. They follow the view.
     * pins: [{ id, parent, slot, mounted }]; the layer is an empty element over the canvas, which only this function fills.
     */
    async pins(canvas, layer, pins) {
        const state = await viewerOf(canvas);
        await state.showing;
        const stage = layer.parentElement, NS = 'http://www.w3.org/2000/svg';
        layer.replaceChildren();
        const lines = layer.appendChild(document.createElementNS(NS, 'svg'));
        const drawn = pins.map((pin, i) => {
            const dot = layer.appendChild(document.createElement('button')), line = lines.appendChild(document.createElementNS(NS, 'path'));
            dot.type = 'button';
            dot.textContent = i + 1;
            dot.tabIndex = -1;
            dot.addEventListener('click', () => state.owner?.invokeMethodAsync('Picked', pin.id));
            return { pin, dot, line };
        });
        const place = () => {
            if (!layer.isConnected) {
                return;
            }
            const base = layer.getBoundingClientRect(), view = canvas.getBoundingClientRect(), slots = new Map();
            for (const { pin, dot, line } of drawn) {
                if (!slots.has(pin.parent)) {
                    slots.set(pin.parent, state.viewer.slotsOf(pin.parent));
                }
                const at = (pin.mounted && state.viewer.middleOf(pin.id)) || slots.get(pin.parent).find(s => s.slot === pin.slot);
                const button = [...stage.querySelectorAll('[data-pin]')].find(b => b.dataset.pin === pin.id), box = button?.getBoundingClientRect(), list = button?.parentElement.getBoundingClientRect();
                dot.hidden = !at;
                dot.toggleAttribute('data-on', button?.getAttribute('aria-pressed') === 'true');
                dot.toggleAttribute('data-empty', !pin.mounted);
                // No line to a button that is scrolled out of its column
                const seen = at && box && box.top + 20 >= list.top && box.top + 20 <= list.bottom;
                line.setAttribute('visibility', seen ? 'visible' : 'hidden');
                if (at) {
                    const x = at.x + view.left - base.left, y = at.y + view.top - base.top;
                    dot.style.left = `${x}px`;
                    dot.style.top = `${y}px`;
                    if (seen) {
                        const left = box.left < view.left;
                        line.setAttribute('d', `M${(left ? box.right : box.left) - base.left} ${box.top + 20 - base.top}L${x} ${y}`);
                    }
                }
            }
        };
        stage.querySelectorAll('.pob-prot-col').forEach(column => { column.onscroll = place; });
        state.viewer.onDraw = place;
        state.viewer.draw();
    },

    shake(canvas) {
        viewers.get(canvas)?.viewer.shake();
    },

    /** Whether the weapon shown can be drawn with its stock folded. Waits for what is still loading. */
    async folds(canvas) {
        const state = viewers.get(canvas);
        await state?.showing;
        return state?.viewer.folds ?? false;
    },

    whereIs(canvas, id) {
        return viewers.get(canvas)?.viewer.whereIs(id) ?? null;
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

/**
 * Carrying an item with the pointer, in place of the browser's own drag, which hides the keyboard:
 * so R can turn what is carried. The page (Squadra.razor) is told when something is picked up, turned and let go.
 */
window.pobratymDrag = (() => {
    const Cell = 52, Slack = 6;
    let page = null, from = null, ghost = null, size = [1, 1], quiet = false;

    const place = e => {
        ghost.style.width = `${size[0] * Cell}px`;
        ghost.style.height = `${size[1] * Cell}px`;
        // The pointer holds the middle of the item's first cell: that cell is where it lands
        ghost.style.left = `${e.clientX - Cell / 2}px`;
        ghost.style.top = `${e.clientY - Cell / 2}px`;
    };
    const stop = () => {
        ghost?.remove();
        ghost = from = null;
        document.body.classList.remove('pob-dragging');
    };

    addEventListener('pointerdown', e => {
        const source = e.button === 0 ? e.target.closest?.('[data-drag-item],[data-drag-held]') : null;
        from = source && page ? { source, x: e.clientX, y: e.clientY, last: e } : null;
    }, true);
    addEventListener('dragstart', e => {
        if (e.target.closest?.('[data-drag-item],[data-drag-held]')) {
            e.preventDefault();
        }
    }, true);
    addEventListener('pointermove', e => {
        if (!from) {
            return;
        }
        if (!ghost) {
            if (Math.hypot(e.clientX - from.x, e.clientY - from.y) < Slack) {
                return;
            }
            const { source } = from;
            size = (source.dataset.dragSize ?? '1x1').split('x').map(Number);
            ghost = document.body.appendChild(document.createElement('div'));
            ghost.className = 'pob-ghost';
            ghost.textContent = source.title;
            document.body.classList.add('pob-dragging');
            page.invokeMethodAsync('DragStart', source.dataset.dragItem ?? null, source.dataset.dragHeld ?? null);
        }
        from.last = e;
        place(e);
        e.preventDefault();
    }, true);
    addEventListener('keydown', e => {
        if (!ghost) {
            return;
        }
        if (e.key === 'r' || e.key === 'R') {
            size.reverse();
            place(from.last);
            page.invokeMethodAsync('DragTurn');
        } else if (e.key === 'Escape') {
            page.invokeMethodAsync('DragDrop', null);
            stop();
        }
        e.preventDefault();
        e.stopPropagation();
    }, true);
    addEventListener('pointerup', e => {
        if (ghost) {
            // Through whatever lies on the cell, so that a taken spot answers "it doesn't fit" instead of nothing
            const cell = document.elementsFromPoint(e.clientX, e.clientY).find(element => element.dataset?.cell);
            page.invokeMethodAsync('DragDrop', cell?.dataset.cell ?? null);
            // The click that follows a drag is not a choice
            quiet = true;
            setTimeout(() => quiet = false, 0);
        }
        stop();
    }, true);
    addEventListener('pointercancel', () => {
        if (ghost) {
            page.invokeMethodAsync('DragDrop', null);
        }
        stop();
    }, true);
    addEventListener('click', e => {
        if (quiet) {
            e.preventDefault();
            e.stopPropagation();
        }
    }, true);

    return { attach: reference => page = reference };
})();
