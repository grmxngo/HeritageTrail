// Moving between pages. The browser itself connects the two documents (see styles/stage.css). This code only says
// which photograph and which title belong together. Without it, or in a browser that does not know the feature,
// pages simply open.
//
// The layout writes this function at the start of the <body> as text: it has to run before the first picture of a page, and a
// separate file would hold the document back while React already starts. So it may only use what is inside it.
type Saved = { shown?: string; at?: Record<string, string | undefined>; left?: Record<string, string | undefined>; seen?: Record<string, { src: string; focus: string }> };
type Activation = { from?: { url: string }; entry?: { url: string }; navigationType?: string };
type Swap = Event & { viewTransition?: { ready: Promise<void>; finished: Promise<void>; updateCallbackDone?: Promise<void>; skipTransition: () => void }; activation?: Activation };

export function pageTransitions() {
  const STORE = 'ht-photographs';
  const read = (): Saved => { try { return JSON.parse(sessionStorage.getItem(STORE) ?? '{}'); } catch { return {}; } };
  const save = (value: Saved) => { try { sessionStorage.setItem(STORE, JSON.stringify(value)); } catch { /* storage is optional */ } };
  const name = (element: Element | null | undefined, value: string) => { if (element instanceof HTMLElement) element.style.viewTransitionName = value; };
  // The next-page photograph has a shade of its own, which becomes the shade of the cover.
  const shade = (link?: Element | null) => {
    if (!link?.matches('.next-page')) return;
    name(document.querySelector('.cover'), 'none');
    name(link, 'cover');
  };
  const samePage = (link: HTMLAnchorElement, url: URL) => link.origin === url.origin && link.pathname === url.pathname;
  // Only the left half of the photograph shows: always on a page that opens with text, in a guide beside a text, elsewhere
  // once the text has covered the cover. It moves as that half, or it would lie over the text until the end.
  // On a phone the text of a guide hides the photograph, which then stays out of the movement.
  const showing = (): 'whole' | 'half' | 'none' => {
    const stage = document.querySelector<HTMLElement>('.stage');
    const phone = innerWidth <= 800, chapters = stage?.dataset.chapters !== undefined;
    if (!stage || innerHeight <= 480 || (phone && !chapters)) return 'whole';
    // A clear strip of photograph above or below the text still counts as whole.
    const strip = innerHeight * .12;
    const from = phone ? innerHeight / 2 : (stage.querySelector('.frame')?.getBoundingClientRect().top ?? 0) + strip;
    const to = phone ? innerHeight / 2 : innerHeight - strip;
    const half = stage.dataset.open !== undefined || [...stage.querySelectorAll(chapters ? '.chapter > .text' : '.panel')].some(text => {
      const { top, bottom } = text.getBoundingClientRect();
      return top <= from && bottom >= to;
    });
    return !half ? 'whole' : phone ? 'none' : 'half';
  };
  // Prepares the frame, and the text over or beside the photograph. The text stays above it, or the edge of a photograph
  // that grows or shrinks would cut through the words.
  const settle = (frame: HTMLElement | null, text: string) => {
    const part = showing();
    if (part === 'half' && frame) {
      // Scrolling moves the photograph over from where the text covers the right half until 1.35 views (photo-aside in
      // stage.css). It leaves and returns at the point it has got to. In a guide and beside a list it is all the way.
      const stage = frame.parentElement!, view = frame.offsetHeight;
      const from = stage.querySelector('.panel')!.getBoundingClientRect().top - stage.getBoundingClientRect().top;
      const moved = stage.matches('[data-open], [data-chapters]') ? 1 : Math.max(0, Math.min(1, (scrollY - from) / (view * 1.35 - from)));
      frame.style.setProperty('--moved', String(moved));
      frame.dataset.half = '';
    }
    if (part === 'none') name(frame, 'none');
    // On a phone the text of a list passes below the photograph instead, and stays there.
    const panel = document.querySelector('.panel');
    const below = innerWidth <= 800 && !panel?.closest('[data-chapters]') && !!frame && panel!.getBoundingClientRect().top < frame.getBoundingClientRect().bottom - 1;
    if (!below) name(panel, text);
    return part;
  };
  let pressed: HTMLAnchorElement | null = null;

  // The reader never has to wait for a movement: a press, a key or the wheel ends it. The moving picture lies over the
  // page, so the press itself reaches only the root element. It is repeated on what is really there.
  let moving: Swap['viewTransition'], caught: Promise<void> | undefined;
  const end = (event: Event) => {
    if (event.type === 'pointerdown') caught = moving?.finished;
    moving?.skipTransition();
  };
  for (const type of ['pointerdown', 'keydown', 'wheel']) addEventListener(type, end, { capture: true, passive: true });
  addEventListener('click', event => {
    const after = caught;
    caught = undefined;
    if (!after || event.target !== document.documentElement) return;
    const { clientX, clientY, ctrlKey, metaKey, shiftKey, altKey } = event;
    after.then(() => {
      const target = document.elementFromPoint(clientX, clientY);
      // Focus from code draws the keyboard outline, so only a field takes it.
      target?.closest<HTMLElement>('input, textarea, select')?.focus({ preventScroll: true });
      target?.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, composed: true, view: window, clientX, clientY, ctrlKey, metaKey, shiftKey, altKey }));
    });
  }, true);

  addEventListener('click', event => { pressed = event.target instanceof Element ? event.target.closest<HTMLAnchorElement>('a[href]') : null; }, true);

  // Leaving: the pressed photograph, or the pinned one, is the one that opens.
  addEventListener('pageswap', event => {
    const { viewTransition, activation } = event as Swap;
    if (activation?.entry) {
      // Back returns to the photograph that was up, and to the link that was pressed here, only to that one.
      const state = read(), used = pressed && samePage(pressed, new URL(activation.entry.url)) ? pressed.getAttribute('href') : null;
      state.at = { ...state.at, [location.pathname]: [...document.querySelectorAll<HTMLElement>('.photographs-stack img[data-on]')].at(-1)?.dataset.key };
      state.left = { ...state.left, [location.pathname]: used ?? undefined };
      save(state);
    }
    if (!viewTransition) return;
    for (const step of [viewTransition.ready, viewTransition.finished, viewTransition.updateCallbackDone]) step?.catch(() => {});
    if (!activation?.entry) return;
    const target = new URL(activation.entry.url);
    // The admin and coordinator pages do not take part. Without this the browser reports an error there.
    if (/^\/(admin|coordinator)(\/|$)/.test(target.pathname)) { viewTransition.skipTransition(); return; }
    const link = pressed && samePage(pressed, target) ? pressed : null;
    const frame = document.querySelector<HTMLElement>('.frame');
    const own = link?.querySelector('.carry');
    const shown = document.querySelector<HTMLElement>('.photographs-stack img[data-on]');
    const state = read();
    state.seen ??= {};
    if (own) {
      name(frame, 'none');
      name(own, 'photo');
      shade(link);
      state.shown = link?.dataset.photo;
      const image = own.querySelector('img');
      if (image && state.shown) state.seen[state.shown] ??= { src: image.currentSrc || image.src, focus: 'background-position:50% 50%' };
    } else {
      state.shown = shown?.dataset.key;
      settle(frame, 'text-before');
    }
    name(link?.querySelector('.name') ?? (activation.navigationType === 'traverse' && scrollY < innerHeight * .4
      ? document.querySelector('.cover h1') : null), 'title');
    save(state);
  });

  // Arriving: show the photograph the reader was looking at, and return it to its place after Back.
  addEventListener('pagereveal', event => {
    const { viewTransition } = event as Swap;
    const activation = (window as { navigation?: { activation?: Activation } }).navigation?.activation;
    const from = activation?.from?.url;
    if (!from) return;
    const back = activation.navigationType === 'traverse';
    const previous = new URL(from);
    const state = read(), left = state.left?.[location.pathname];
    const link = back && left ? [...document.querySelectorAll<HTMLAnchorElement>('main a[href]')]
      .find(a => a.getAttribute('href') === left && samePage(a, previous) && a.querySelector('.name')) : null;
    const stage = document.querySelector<HTMLElement>('.stage');
    const frame = document.querySelector<HTMLElement>('.frame');
    const part = !back && location.hash && document.getElementById(decodeURIComponent(location.hash.slice(1)));
    const wanted = (link || part || null)?.dataset.photo ?? (back ? state.at?.[location.pathname] : undefined) ?? stage?.dataset.first;
    const seen = wanted ? state.seen?.[wanted] : undefined;
    // The stage starts with its first photograph. Cover it with the wanted one until the page takes over.
    const keep = document.querySelector<HTMLElement>('.photograph-kept');
    if (keep && seen && document.querySelector<HTMLElement>('.photographs-stack img')?.dataset.key !== wanted) {
      keep.style.cssText = `background-image:url("${seen.src}");${seen.focus}`;
      keep.dataset.key = wanted;
      // The page clears it when its own photograph is up. When it was quicker than this event, time does.
      setTimeout(() => { if (frame?.querySelector(`img[data-on][data-key="${wanted}"]`)) keep.removeAttribute('style'); }, 1500);
    }
    if (link) {
      link.dataset.kept = '';
      stage?.dispatchEvent(new Event('ht-kept'));
    }
    if (!viewTransition) return;
    moving = viewTransition;
    const root = document.documentElement;
    const own = back && link?.querySelector('.carry');
    let moves: string = 'whole';
    if (own) { name(frame, 'none'); name(own, 'photo'); shade(link); }
    else moves = settle(frame, 'text-after');
    name(back ? link?.querySelector('.name') : document.querySelector('.cover h1'), 'title');
    root.classList.toggle('same-photograph', moves !== 'none' && !!wanted && wanted === state.shown);
    root.classList.toggle('going-back', back);
    const finish = () => {
      if (moving === viewTransition) moving = undefined;
      root.classList.remove('same-photograph', 'going-back');
      delete frame?.dataset.half;
      for (const element of document.querySelectorAll<HTMLElement>('[style*=view-transition]')) element.style.viewTransitionName = '';
    };
    viewTransition.ready.catch(() => { /* a second press replaces the first */ });
    viewTransition.finished.then(finish, finish);
  });

  // The photographs a reader has seen, so the next page can show one before its own copy has loaded.
  (window as { rememberPhotograph?: unknown }).rememberPhotograph = (key: string, src: string, focus: string) => {
    const state = read();
    state.seen = { ...state.seen, [key]: { src, focus } };
    save(state);
  };
}
