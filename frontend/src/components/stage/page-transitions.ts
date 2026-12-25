// Moving between pages. The browser itself connects the two documents (see styles/stage.css). This code only says
// which photograph and which title belong together. Without it, or in a browser that does not know the feature,
// pages simply open.
//
// The layout writes this function at the start of the <body> as text: it has to run before the first picture of a page, and a
// separate file would hold the document back while React already starts. So it may only use what is inside it.
type Saved = { shown?: string; seen?: Record<string, { src: string; focus: string }> };
type Activation = { from?: { url: string }; entry?: { url: string }; navigationType?: string };
type Swap = Event & { viewTransition?: { ready: Promise<void>; finished: Promise<void>; updateCallbackDone?: Promise<void> }; activation?: Activation };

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
  const showing = () => {
    const stage = document.querySelector<HTMLElement>('.stage');
    const phone = innerWidth <= 800, chapters = stage?.dataset.chapters !== undefined;
    if (!stage || innerHeight <= 480 || (phone && !chapters)) return { part: 'whole', under: false };
    const beside = chapters && [...stage.querySelectorAll('.chapter > .text')].some(text => {
      const { top, bottom } = text.getBoundingClientRect();
      return top < innerHeight / 2 && bottom > innerHeight / 2;
    });
    const half = stage.dataset.open !== undefined || (chapters ? beside : scrollY > innerHeight / 2);
    return { part: !half ? 'whole' : phone ? 'none' : 'half', under: !half };
  };
  // Prepares the frame, and the text that lies over a whole photograph, which stays over it.
  const settle = (frame: HTMLElement | null, text: string) => {
    const { part, under } = showing();
    if (part === 'half' && frame) frame.dataset.half = '';
    if (part === 'none') name(frame, 'none');
    if (under) name(document.querySelector('.panel'), text);
  };
  let pressed: HTMLAnchorElement | null = null;

  addEventListener('click', event => { pressed = event.target instanceof Element ? event.target.closest<HTMLAnchorElement>('a[href]') : null; }, true);

  // Leaving: the pressed photograph, or the pinned one, is the one that opens.
  addEventListener('pageswap', event => {
    const { viewTransition, activation } = event as Swap;
    if (!viewTransition) return;
    // The admin console does not take part, so the browser cancels the movement there.
    for (const step of [viewTransition.ready, viewTransition.finished, viewTransition.updateCallbackDone]) step?.catch(() => {});
    if (!activation?.entry) return;
    const target = new URL(activation.entry.url);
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
    const link = back ? [...document.querySelectorAll<HTMLAnchorElement>('main a[href]')].find(a => samePage(a, previous) && a.querySelector('.name')) : null;
    const stage = document.querySelector<HTMLElement>('.stage');
    const frame = document.querySelector<HTMLElement>('.frame');
    const part = !back && location.hash && document.getElementById(decodeURIComponent(location.hash.slice(1)));
    const wanted = (link || part || null)?.dataset.photo ?? stage?.dataset.first;
    const state = read();
    const seen = wanted ? state.seen?.[wanted] : undefined;
    // The stage starts with its first photograph. Cover it with the wanted one until the page takes over.
    const keep = document.querySelector<HTMLElement>('.photograph-kept');
    if (keep && seen && document.querySelector<HTMLElement>('.photographs-stack img')?.dataset.key !== wanted) {
      keep.style.cssText = `background-image:url("${seen.src}");${seen.focus}`;
      keep.dataset.key = wanted;
      // The page clears it when its own photograph is up. When it was quicker than this event, time does.
      setTimeout(() => { if (frame?.dataset.live) keep.removeAttribute('style'); }, 1500);
    }
    if (link) {
      link.dataset.kept = '';
      stage?.dispatchEvent(new Event('ht-kept'));
    }
    if (!viewTransition) return;
    const root = document.documentElement;
    const own = back && link?.querySelector('.carry');
    if (own) { name(frame, 'none'); name(own, 'photo'); shade(link); }
    else settle(frame, 'text-after');
    name(back ? link?.querySelector('.name') : document.querySelector('.cover h1'), 'title');
    root.classList.toggle('same-photograph', !!wanted && wanted === state.shown);
    root.classList.toggle('going-back', back);
    const finish = () => {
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
