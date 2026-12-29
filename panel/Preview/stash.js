// The stash page's hands: choosing, carrying and turning things on the boards. What fits where is asked to the page (Deposito.razor).
//
//   [data-board="container|compartment" data-columns data-rows]   a compartment
//   [data-thing="id" data-size="2x1" data-turned]                 something in it
window.pobratymStash = (() => {
    const Slack = 6, Edge = 60;
    let page = null, down = null, carry = null, band = null, mark = null, scrolling = 0;

    const near = (element, selector) => element?.closest?.(selector) ?? null;
    const cellOf = board => board.getBoundingClientRect().width / board.dataset.columns;
    const typing = e => near(e.target, 'input,select,textarea') !== null;

    function unmark() {
        mark?.remove();
        mark = null;
    }

    function stop() {
        carry?.ghost.remove();
        band?.box.remove();
        unmark();
        carry = band = down = null;
        cancelAnimationFrame(scrolling);
        document.body.classList.remove('pob-dragging');
    }

    /** The board under the pointer, and the cell where the top left corner of what is carried would go. */
    function spot(x, y) {
        const under = document.elementsFromPoint(x, y);
        const board = under.find(element => element.dataset?.board);
        if (!board) {
            return null;
        }
        const area = board.getBoundingClientRect(), cell = cellOf(board);
        const on = under.find(element => element.dataset?.thing && element.dataset.thing !== carry.id && board.contains(element));
        return {
            board, cell, on: on?.dataset.thing ?? null,
            x: Math.floor((x - area.left) / cell) - carry.grip[0],
            y: Math.floor((y - area.top) / cell) - carry.grip[1],
        };
    }

    async function follow() {
        const { x, y } = carry.at, cell = carry.cell;
        Object.assign(carry.ghost.style, {
            width: `${carry.size[0] * cell}px`, height: `${carry.size[1] * cell}px`,
            left: `${x - (carry.grip[0] + .5) * cell}px`, top: `${y - (carry.grip[1] + .5) * cell}px`,
        });
        const here = spot(x, y);
        const key = here && [here.board.dataset.board, here.x, here.y, here.on, carry.turned].join('|');
        if (key === carry.key) {
            return;
        }
        carry.key = key;
        unmark();
        if (!here) {
            return;
        }
        const mine = carry;
        const answer = await page.invokeMethodAsync('Over', here.board.dataset.board, here.x, here.y, carry.turned, here.on);
        if (carry !== mine || carry.key !== key) {
            return;
        }
        unmark();
        const target = answer === 'unisci' || answer === 'dentro' ? here.board.querySelector(`[data-thing="${here.on}"]`) : null;
        mark = here.board.appendChild(document.createElement('div'));
        mark.className = 'pob-st-mark';
        mark.dataset.fit = answer;
        mark.textContent = answer === 'unisci' ? 'unisci' : answer === 'dentro' ? 'metti dentro' : '';
        Object.assign(mark.style, target
            ? { left: `${target.offsetLeft}px`, top: `${target.offsetTop}px`, width: `${target.offsetWidth}px`, height: `${target.offsetHeight}px` }
            : { left: `${here.x * here.cell}px`, top: `${here.y * here.cell}px`, width: `${carry.size[0] * here.cell}px`, height: `${carry.size[1] * here.cell}px` });
    }

    /** The stash is longer than the screen: near its edge it scrolls by itself. */
    function scroll() {
        const at = carry?.at ?? band?.at;
        if (!at) {
            return;
        }
        const box = document.elementsFromPoint(at.x, at.y).find(element => element.classList.contains('pob-st-scroll'));
        if (box) {
            const area = box.getBoundingClientRect();
            const push = at.y < area.top + Edge ? at.y - area.top - Edge : at.y > area.bottom - Edge ? at.y - area.bottom + Edge : 0;
            if (push) {
                box.scrollTop += push / 5;
                carry ? follow() : stretch();
            }
        }
        scrolling = requestAnimationFrame(scroll);
    }

    function stretch() {
        const area = band.board.getBoundingClientRect(), x = band.at.x - area.left, y = band.at.y - area.top;
        const [left, top] = [Math.max(0, Math.min(x, band.x)), Math.max(0, Math.min(y, band.y))];
        Object.assign(band.box.style, { left: `${left}px`, top: `${top}px`, width: `${Math.min(area.width, Math.max(x, band.x)) - left}px`, height: `${Math.min(area.height, Math.max(y, band.y)) - top}px` });
    }

    addEventListener('pointerdown', e => {
        const board = near(e.target, '[data-board]');
        if (!page || e.button !== 0 || !board || near(board, '[data-still]')) {
            return;
        }
        down = { x: e.clientX, y: e.clientY, board, thing: near(e.target, '[data-thing]') };
        e.preventDefault();
        document.activeElement?.blur?.();
    }, true);

    addEventListener('pointermove', e => {
        if (!down) {
            return;
        }
        const at = { x: e.clientX, y: e.clientY };
        if (!carry && !band) {
            if (Math.hypot(at.x - down.x, at.y - down.y) < Slack) {
                return;
            }
            document.body.classList.add('pob-dragging');
            if (down.thing) {
                const { thing, board } = down, area = thing.getBoundingClientRect(), cell = cellOf(board);
                const size = thing.dataset.size.split('x').map(Number);
                const ghost = document.body.appendChild(document.createElement('div'));
                ghost.className = 'pob-ghost';
                ghost.textContent = thing.title;
                carry = {
                    id: thing.dataset.thing, size, ghost, cell, at, key: undefined, turned: thing.hasAttribute('data-turned'),
                    grip: [0, 1].map(i => Math.min(size[i] - 1, Math.floor(((i ? down.y - area.top : down.x - area.left)) / cell))),
                };
                page.invokeMethodAsync('Lift', carry.id).then(count => {
                    if (count > 1) {
                        ghost.textContent = `${count} oggetti`;
                    }
                });
            } else {
                const area = down.board.getBoundingClientRect(), box = down.board.appendChild(document.createElement('div'));
                box.className = 'pob-st-band';
                band = { board: down.board, box, at, x: down.x - area.left, y: down.y - area.top };
            }
            scrolling = requestAnimationFrame(scroll);
        }
        (carry ?? band).at = at;
        carry ? follow() : stretch();
        e.preventDefault();
    }, true);

    addEventListener('pointerup', e => {
        if (!down) {
            return;
        }
        if (carry) {
            carry.at = { x: e.clientX, y: e.clientY };
            const here = spot(e.clientX, e.clientY);
            page.invokeMethodAsync('Drop', here?.board.dataset.board ?? null, here?.x ?? 0, here?.y ?? 0, carry.turned, here?.on ?? null);
        } else if (band) {
            const area = band.box.getBoundingClientRect();
            const inside = [...band.board.querySelectorAll('[data-thing]')].filter(thing => {
                const own = thing.getBoundingClientRect();
                return own.left < area.right && own.right > area.left && own.top < area.bottom && own.bottom > area.top;
            });
            page.invokeMethodAsync('Band', inside.map(thing => thing.dataset.thing), e.ctrlKey || e.metaKey || e.shiftKey);
        } else {
            page.invokeMethodAsync('Click', down.thing?.dataset.thing ?? null, e.ctrlKey || e.metaKey || e.shiftKey);
        }
        stop();
    }, true);

    addEventListener('pointercancel', () => stop(), true);

    // From the keyboard: a real click has already been told on pointerup
    addEventListener('click', e => {
        const thing = e.detail === 0 ? near(e.target, '[data-thing]') : null;
        if (page && thing && !near(thing, '[data-still]')) {
            page.invokeMethodAsync('Click', thing.dataset.thing, e.ctrlKey || e.metaKey || e.shiftKey);
        }
    });

    addEventListener('dblclick', e => {
        const thing = near(e.target, '[data-thing]');
        if (page && thing && !near(thing, '[data-still]')) {
            page.invokeMethodAsync('Open', thing.dataset.thing);
        }
    }, true);

    addEventListener('keydown', e => {
        if (!page || typing(e) || document.querySelector('[role=dialog]')) {
            return;
        }
        const key = e.key.toLowerCase();
        if (carry) {
            if (key === 'r') {
                carry.size.reverse();
                carry.grip = [0, 0];
                carry.turned = !carry.turned;
                carry.key = undefined;
                follow();
            } else if (key === 'escape') {
                stop();
            }
            e.preventDefault();
            return;
        }
        const command = e.ctrlKey || e.metaKey ? { z: e.shiftKey ? 'ripeti' : 'annulla', y: 'ripeti', a: 'tutto' }[key] : { r: 'gira', delete: 'elimina', escape: 'niente' }[key];
        if (command) {
            e.preventDefault();
            page.invokeMethodAsync('Key', command);
        }
    }, true);

    return {
        attach: reference => { page = reference; },
        detach: () => { stop(); page = null; },
    };
})();
