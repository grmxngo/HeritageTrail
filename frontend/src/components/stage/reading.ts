// Follows the reader. One line on the screen decides which step is current; the current step names its photograph.
// Steps are elements with data-step and data-photo. Years (.years li) and section links (.sections a) use the same line.
type Marked = { element: HTMLElement; top: number };

const phone = () => window.matchMedia('(max-width: 800px)').matches;
const topOf = (element: Element) => element.getBoundingClientRect().top + window.scrollY;
const mark = (element: HTMLElement, name: string, on: boolean) => {
  if (on) element.setAttribute(name, '');
  else element.removeAttribute(name);
};

export function followReader(stage: HTMLElement, show: (photo: string) => void, prepare: (photos: string[]) => void) {
  const panel = stage.querySelector<HTMLElement>('.panel')!;
  const frame = stage.querySelector<HTMLElement>('.frame')!;
  const row = stage.querySelector<HTMLElement>('.sections');
  const open = stage.hasAttribute('data-open'), chapters = stage.hasAttribute('data-chapters');
  const first = stage.dataset.first ?? '';
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)');
  let steps: Marked[] = [], texts: Marked[] = [], years: Marked[] = [], parts: (Marked & { link: HTMLElement })[] = [];
  let queued = 0, waiting = 0, wanted = '', scrolled = -Infinity, chosen: HTMLElement | null = stage.querySelector<HTMLElement>('[data-kept]');
  let kept = !!chosen;

  const list = (selector: string) => [...stage.querySelectorAll<HTMLElement>(selector)].filter(item => item.offsetParent);
  // In a list the photograph waits until scrolling rests: one fade after another makes some computers stutter.
  // Elsewhere it changes while the reader scrolls.
  const want = (photo = '') => {
    if (!open && photo === wanted) return;
    window.clearTimeout(waiting);
    wanted = photo;
    if (photo) waiting = window.setTimeout(show, open && performance.now() - scrolled < 600 ? 400 : 90, photo);
  };

  function measure() {
    steps = list('[data-step]').map(element => ({ element, top: topOf(element) }));
    texts = chapters ? list('.chapter > .text').map(element => ({ element, top: topOf(element) })) : [];
    years = list('.years li').map(element => ({ element, top: topOf(element) }));
    parts = [...(row?.querySelectorAll<HTMLElement>('a') ?? [])].flatMap(link => {
      const element = document.getElementById(link.getAttribute('href')!.slice(1));
      return element ? [{ link, element, top: topOf(element) }] : [];
    });
    read();
  }

  function read() {
    queued = 0;
    const height = window.innerHeight, small = phone();
    // Where the browser does not tie these two to scrolling itself (reduced motion, Firefox), they change here.
    if (!open) {
      mark(frame, 'data-reading', window.scrollY > height * .2);
      const middle = window.scrollY + height / 2;
      mark(frame, 'data-beside', chapters
        ? texts.some(({ element, top }) => top <= middle && top + element.offsetHeight >= middle)
        : window.scrollY + 64 >= topOf(panel));
    }
    // On a phone the photograph covers the upper part of the screen.
    const upper = Math.max(small ? .52 : 0, .3);
    const progress = Math.max(0, Math.min(1, (window.scrollY + 64 - topOf(panel)) / Math.max(1, panel.offsetHeight - height + 64)));
    // The line moves down at the end, so the last steps get their turn too.
    const line = window.scrollY + height * (open ? upper + (.95 - upper) * progress
      : (small && !chapters ? .7 : .55) + .4 * Math.max(0, (progress - .85) / .15));
    let current: Marked | undefined;
    for (const step of steps) if (step.top <= line) current = step;
    if (open) current ??= steps[0];
    if (chosen) current = steps.find(step => step.element.contains(chosen)) ?? current;
    for (const step of steps) mark(step.element, 'data-on', step === current);
    const at = current ? steps.indexOf(current) : -1;
    prepare(steps.slice(Math.max(0, at - 1), at + 3).flatMap(step => step.element.dataset.photo ?? []));
    years.forEach((year, at) => {
      const passed = years[at + 1]?.top <= line;
      mark(year.element, 'data-on', year.top <= line && !passed);
      mark(year.element, 'data-done', passed);
    });
    if (parts.length) {
      // The section right under the header and the row of links, not one that only shows further down.
      const under = window.scrollY + 64 + row!.offsetHeight + 40;
      let part = parts[0];
      for (const item of parts) if (current && open ? item.element.contains(current.element) : item.top <= under) part = item;
      if (!part.link.hasAttribute('data-on')) {
        for (const item of parts) mark(item.link, 'data-on', item === part);
        row!.style.setProperty('--at', part.link.offsetLeft + 'px');
        row!.style.setProperty('--wide', String(part.link.offsetWidth / 100));
        row!.scrollTo({ left: part.link.offsetLeft - 40, behavior: calm.matches ? 'auto' : 'smooth' });
      }
    }
    // The rows of a list also pass under a resting pointer.
    if (open || !chosen) want(chosen ? chosen.dataset.photo : current ? current.element.dataset.photo : first);
  }

  // Pointing at a place, or reaching it with the keyboard, shows its photograph.
  const linkOf = (event: Event) => (event.target as Element).closest<HTMLElement>('a[data-photo]');
  const enter = (event: PointerEvent | FocusEvent) => {
    if ('pointerType' in event && event.pointerType === 'touch') return;
    const link = linkOf(event);
    if (!link) return;
    kept = false;
    if (link !== chosen) { chosen = link; want(link.dataset.photo); read(); }
  };
  const leave = (event: PointerEvent | FocusEvent) => {
    const link = linkOf(event);
    if (link && !link.contains(event.relatedTarget as Node | null)) { chosen = null; read(); }
  };
  // After Back, the place just visited stays chosen until the reader moves.
  const release = () => { if (kept) { kept = false; chosen = null; read(); } };
  // The transition may name that place after this code has started.
  const keep = () => {
    chosen = stage.querySelector<HTMLElement>('[data-kept]');
    kept = !!chosen;
    if (chosen) { want(chosen.dataset.photo); read(); }
  };
  const scroll = () => { scrolled = performance.now(); queued ||= requestAnimationFrame(read); };
  // A section link moves there on the same page.
  const press = (event: MouseEvent) => {
    const link = (event.target as Element).closest<HTMLAnchorElement>('.sections a');
    const part = link && document.getElementById(link.hash.slice(1));
    if (!part || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    window.history.replaceState(window.history.state, '', link.hash);
    part.scrollIntoView({ behavior: calm.matches ? 'auto' : 'smooth' });
  };

  const controller = new AbortController(), { signal } = controller;
  window.addEventListener('scroll', scroll, { passive: true, signal });
  for (const type of ['wheel', 'touchmove', 'keydown', 'pointermove'] as const) window.addEventListener(type, release, { passive: true, signal });
  // While a page scrolls, its links pass under a resting pointer. Only a list follows them; elsewhere the pointer has to move.
  stage.addEventListener(open ? 'pointerover' : 'pointermove', enter, { passive: true, signal });
  stage.addEventListener('pointerout', leave, { signal });
  stage.addEventListener('focusin', enter, { signal });
  stage.addEventListener('focusout', leave, { signal });
  stage.addEventListener('ht-kept', keep, { signal });
  stage.addEventListener('click', press, { signal });
  const observer = new ResizeObserver(measure);
  observer.observe(document.body);
  if (chosen) show(chosen.dataset.photo ?? first);
  measure();
  return () => { controller.abort(); observer.disconnect(); window.clearTimeout(waiting); cancelAnimationFrame(queued); };
}
