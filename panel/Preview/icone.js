// Small pictures of the items, drawn from the game's models the first time they are seen and then kept on this PC.
//
//   <pob-icona item="5447a9cd4bdc2dbd208b4567" build="..." w="160" h="120">what to show meanwhile, or without a model</pob-icona>
//
// `item` is the template id, or the id of a garment or a head (ClothingChoice.Id): a tile taller than wide suits trousers. `build` is optional: one of the ready-made builds, else the standard one.
// `arma` is for a weapon of the armory instead: WeaponBuild.ToPicture(), with the weapon's id in `item`. `w` and `h` are the pixels
// of the picture. `girata` shows an item laid on its side in a grid: `w` and `h` stay those of the space it takes. The `stato` attribute says how it went: "attesa", "pronta" or "manca".
const AT_ONCE = 4;
const waiting = new Set(), pictures = new Map();
let running = 0, artist = null, turn = Promise.resolve();

function addressOf(tile) {
    const w = tile.getAttribute('w') || 160, h = tile.getAttribute('h') || 120, turned = tile.hasAttribute('girata');
    return '/3d/icona?' + new URLSearchParams({
        id: tile.getAttribute('item'), w: turned ? h : w, h: turned ? w : h,
        ...(tile.getAttribute('build') ? { build: tile.getAttribute('build') } : {}),
        ...(tile.getAttribute('arma') ? { arma: tile.getAttribute('arma') } : {}),
    });
}

/** An address for an <img>, or null when the item has no model. */
async function pictureOf(address) {
    const answer = await fetch(address);
    if (!answer.ok) {
        return null;
    }
    if (answer.headers.get('content-type').startsWith('image/')) {
        return URL.createObjectURL(await answer.blob());
    }
    const items = await answer.json();
    const viewer = await (artist ??= import('/3d/viewer.js').then(m => new m.Viewer(document.createElement('canvas'), { small: true })));
    // A garment comes as the skeleton and the piece that hangs on it
    const garment = items[0].slot === 'scheletro' ? items[1] : null;
    if (!await viewer.prepare(items)) {
        return null;
    }
    // Loading goes in parallel, drawing one at a time: there is one canvas for all
    const size = new URLSearchParams(address.split('?')[1]);
    const drawn = turn.then(async () => {
        await viewer.show(garment ? { body: { skeleton: items[0].model, parts: [garment.model] } } : { items });
        return garment ? viewer.portrait(+size.get('w'), +size.get('h'), garment.slot) : viewer.picture(+size.get('w'), +size.get('h'));
    });
    turn = drawn.catch(() => null);
    const picture = await drawn;
    fetch(address, { method: 'PUT', body: picture }).catch(() => null);
    return URL.createObjectURL(picture);
}

function next() {
    while (running < AT_ONCE && waiting.size) {
        const tile = waiting.values().next().value, address = tile.address;
        waiting.delete(tile);
        running++;
        if (!pictures.has(address)) {
            pictures.set(address, pictureOf(address).catch(e => { console.warn(address, e.message); return null; }));
        }
        pictures.get(address).then(url => tile.put(address, url)).finally(() => { running--; next(); });
    }
}

// Only what is on screen, or about to be, is drawn: a long list that is scrolled past costs nothing
const watcher = new IntersectionObserver(entries => {
    for (const { target, isIntersecting } of entries) {
        isIntersecting ? waiting.add(target) : waiting.delete(target);
    }
    next();
}, { rootMargin: '200px', scrollMargin: '200px' });

customElements.define('pob-icona', class extends HTMLElement {
    static observedAttributes = ['item', 'build', 'arma', 'w', 'h', 'girata'];
    #image = new Image();
    address = '';

    constructor() {
        super();
        const style = document.createElement('style');
        style.textContent = ':host{display:inline-grid;grid-template:minmax(0,100%)/minmax(0,100%);place-items:center;overflow:hidden}img{width:100%;height:100%;object-fit:contain}img:not([src]){display:none}:host([girata]){container-type:size}:host([girata]) img{width:100cqh;height:100cqw;transform:rotate(90deg)}:host([stato=pronta]) slot{display:none}';
        this.#image.alt = '';
        // A drag takes the whole tile, not the picture alone
        this.#image.draggable = false;
        this.#image.part = 'immagine';
        this.attachShadow({ mode: 'open' }).append(style, this.#image, document.createElement('slot'));
    }

    connectedCallback() {
        this.#ask();
    }

    disconnectedCallback() {
        watcher.unobserve(this);
        waiting.delete(this);
        this.address = '';
    }

    attributeChangedCallback() {
        if (this.isConnected) {
            this.#ask();
        }
    }

    put(address, url) {
        // Blazor may have given this tile another item meanwhile
        if (address === this.address) {
            url ? this.#image.src = url : this.#image.removeAttribute('src');
            this.setAttribute('stato', url ? 'pronta' : 'manca');
        }
    }

    #ask() {
        const address = this.getAttribute('item') ? addressOf(this) : '';
        if (address === this.address) {
            return;
        }
        this.address = address;
        this.#image.removeAttribute('src');
        this.setAttribute('stato', address ? 'attesa' : 'manca');
        // Observing again makes the watcher say at once whether it is on screen
        watcher.unobserve(this);
        waiting.delete(this);
        address && watcher.observe(this);
    }
});
