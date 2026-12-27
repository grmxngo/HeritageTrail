// admin.js — behaviour the admin and coordinator pages need beyond plain HTML. Every form also works without it.

// ---- Questions before something final ------------------------------------------------------------------
// A form with data-confirm is held back until the question is answered in one shared dialog. The button that
// was pressed names the answer, so a new form only needs the attribute.
const question = document.createElement('dialog');
question.className = 'question';
question.setAttribute('aria-labelledby', 'question-text');
question.innerHTML = '<form method="dialog"><p id="question-text"></p><div class="action-row">' +
  '<button class="btn btn-primary" value="yes"></button><button class="btn btn-ghost" value="">Go back</button></div></form>';
document.body.append(question);
let held = null;
document.addEventListener('submit', event => {
  const form = event.target;
  if (!form.dataset.confirm || form.dataset.confirmed) return;
  event.preventDefault();
  held = { form, button: event.submitter };
  question.querySelector('p').textContent = form.dataset.confirm;
  const yes = question.querySelector('[value=yes]');
  yes.textContent = event.submitter?.textContent.trim() || 'Continue';
  // What cannot be undone keeps the warning colour of the button that asked.
  yes.className = event.submitter?.matches('.inline-del, .btn-danger') ? 'btn btn-danger' : 'btn btn-primary';
  question.returnValue = '';
  question.showModal();
});
question.addEventListener('close', () => {
  if (question.returnValue !== 'yes' || !held) return;
  held.form.dataset.confirmed = 'yes';
  try { held.form.requestSubmit(held.button); }
  finally { delete held.form.dataset.confirmed; held = null; }
});

function enableConfirmations(root) {
  if (typeof question.showModal !== 'function') return;
  for (const guard of root.querySelectorAll('form[data-confirm] > .confirmation-guard')) {
    guard.disabled = false;
  }
  root.querySelector('#confirmation-warning')?.remove();
}
enableConfirmations(document);

// Browsers stop at the first empty field. Show every problem of a content form at once, before anything is sent,
// so chosen files are kept. The server checks the same rules again.
// A form that is too heavy never reaches the server, so its files are weighed before it is sent.
const MB = 1024 * 1024;
const { maxFile, maxRequest } = document.body.dataset;
function weigh(field) {
  const files = [...field.files];
  const heavy = files.find(file => file.size > maxFile);
  const total = files.reduce((sum, file) => sum + file.size, 0);
  field.setCustomValidity(heavy ? `${heavy.name} is ${(heavy.size / MB).toFixed(1)} MB. Choose a photograph of ${maxFile / MB} MB or smaller.`
    // The rest of the form needs a little room too.
    : total > maxRequest - MB ? `These photographs are ${Math.round(total / MB)} MB together. Add at most ${Math.floor(maxRequest / MB) - 1} MB at a time.` : '');
}

for (const form of document.querySelectorAll('.admin-form')) {
  form.noValidate = true;
  // A message goes away once its field is right.
  form.addEventListener('input', ({ target: field }) => {
    if (field.type === 'file') weigh(field);
    const message = field.name && form.querySelector('.field-error[data-valmsg-for="' + field.name + '"]');
    if (!message?.textContent || !field.validity.valid) return;
    message.textContent = '';
    field.setAttribute('aria-invalid', 'false');
  });
  form.addEventListener('submit', event => {
    const invalid = [];
    for (const field of form.elements) {
      if (field.type === 'file') weigh(field);
      let message = field.name && form.querySelector('.field-error[data-valmsg-for="' + field.name + '"]');
      if (!message && field.willValidate && !field.checkValidity()) {
        message = document.createElement('span');
        message.className = 'field-error';
        message.dataset.valmsgFor = field.name;
        field.after(message);
      }
      if (field.willValidate && !field.checkValidity()) {
        invalid.push(field);
        // Only the label's own words: a field inside its label has the last message there too.
        // The browser's own message would follow the language of the browser.
        const label = field.labels?.[0]?.firstChild?.textContent.trim() || 'This field';
        if (message) message.textContent = field.validity.valueMissing ? field.dataset.valRequired || label + ' is required.'
          : field.validity.customError ? field.validationMessage
          : field.validity.tooShort ? `${label} must be at least ${field.minLength} characters.`
          : field.validity.rangeUnderflow || field.validity.rangeOverflow ? `${label} must be between ${field.min} and ${field.max}.`
          : label + ' is not valid.';
      } else if (message) message.textContent = '';
      if (message) field.setAttribute('aria-invalid', String(!field.validity.valid));
    }
    if (!invalid.length) {
      // Photographs take a few seconds. Say so, and take no second press.
      const { submitter } = event;
      if (event.defaultPrevented || !submitter) return;
      submitter.dataset.label = submitter.textContent;
      submitter.textContent = 'Saving…';
      setTimeout(() => { submitter.disabled = true; });
      return;
    }
    event.preventDefault();
    invalid[0].closest('details')?.setAttribute('open', '');
    invalid[0].focus();
  });
}

// Back may show the page as it was left.
addEventListener('pageshow', ({ persisted }) => {
  if (persisted) for (const button of document.querySelectorAll('.admin-form button[data-label]')) {
    button.textContent = button.dataset.label;
    button.disabled = false;
  }
});

// ---- Replies -------------------------------------------------------------------------------------------
// Sending one reply loads the page again, and a session can end while somebody writes. What is typed stays in this
// tab until the page shows it as the saved reply.
for (const box of document.querySelectorAll('.reply-form textarea')) {
  const key = 'ht-' + box.id;
  const draft = sessionStorage.getItem(key);
  if (draft?.trim() === box.defaultValue.trim()) sessionStorage.removeItem(key);
  else if (draft) {
    box.value = draft;
    box.closest('details').open = true;
  }
  box.addEventListener('input', () => {
    if (box.value.trim()) sessionStorage.setItem(key, box.value);
    else sessionStorage.removeItem(key);
  });
}

// ---- Lists ---------------------------------------------------------------------------------------------
const plain = text => text.normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/gi, 'd').toLowerCase();

// The search box of a list. It compares the visible text of every entry.
function filterList() {
  const filter = document.querySelector('.list-filter');
  if (!filter) return;
  const words = plain(filter.querySelector('input').value).split(/\s+/).filter(Boolean);
  const entries = [...document.querySelectorAll('.records tbody tr, .gallery-item, .records-list li')];
  for (const entry of entries) entry.hidden = !words.every(word => plain(entry.textContent).includes(word));
  filter.querySelector('p').hidden = entries.some(entry => !entry.hidden);
}

// Times arrive in UTC. Show them in the time zone of this computer.
function showTimes() {
  for (const moment of document.querySelectorAll('time[data-moment]')) {
    const at = new Date(moment.dateTime);
    const two = value => String(value).padStart(2, '0');
    moment.textContent = at.getDate() + ' ' + at.toLocaleString('en-US', { month: 'short' }) + ' ' + at.getFullYear()
      + (moment.dataset.moment === 'time' ? ' ' + two(at.getHours()) + ':' + two(at.getMinutes()) : '');
  }
}
document.addEventListener('input', event => { if (event.target.closest('.list-filter')) filterList(); });
filterList();
showTimes();

// A rejected form loses the file handles. Keep its notes in multipart order.
const picker = document.querySelector('[name="Input.Photos"]');
if (picker) {
  const container = document.getElementById('new-photos');
  const template = document.getElementById('photo-template');
  const updateCrop = row => {
    const [x, y] = row.querySelectorAll('input[type=number]');
    row.querySelector('img').style.objectPosition = x.value + '% ' + y.value + '%';
  };
  document.querySelectorAll('.photo-note').forEach(updateCrop);
  document.querySelector('.photo-editor').addEventListener('input', event => {
    const row = event.target.closest('.photo-note');
    if (row) updateCrop(row);
  });
  picker.addEventListener('change', () => {
    const old = [...container.children];
    for (const img of container.querySelectorAll('img[src]')) URL.revokeObjectURL(img.src);
    container.replaceChildren();
    Array.from(picker.files).forEach((file, i) => {
      const row = old[i] && !old[i].dataset.file ? old[i] : template.content.firstElementChild.cloneNode(true);
      row.dataset.file = file.name;
      row.querySelector('legend').textContent = 'Photograph ' + (i + 1) + ' / ' + file.name;
      row.querySelectorAll('input').forEach(input => input.name = input.name.replace('INDEX', String(i)));
      const img = row.querySelector('img');
      img.src = URL.createObjectURL(file);
      img.hidden = false;
      updateCrop(row);
      container.append(row);
    });
  });
}

// ---- Programme pages -----------------------------------------------------------------------------------
// They follow what other people do, and a check-in is sent without leaving the page. Both reuse the page the
// server renders, so permissions and form tokens stay in one place.
const watched = document.querySelector('[data-programme-watch]');
if (watched) {
  const main = document.getElementById('main');
  const toast = document.createElement('div');
  toast.className = 'programme-toast';
  toast.setAttribute('role', 'status');
  document.body.append(toast);
  let version = watched.dataset.programmeWatch;
  // The start of this visit goes with every reading, so what is new stays marked until the person leaves.
  const visit = { headers: { 'X-Visit': watched.dataset.visit ?? '' } };
  let edited = false; // Someone is filling in a form: never replace it.
  let queue = Promise.resolve(); // Check-ins are sent one after another, however fast they are pressed.
  let sending = 0;
  let hide;

  function notify(message) {
    clearTimeout(hide);
    toast.textContent = message;
    hide = setTimeout(() => { toast.textContent = ''; }, 5000);
  }

  // Show the new state of the page. A person who changed group moves there, so the eye can follow.
  function replace(page) {
    const rows = () => [...main.querySelectorAll('[data-key]')];
    const before = new Map(rows().map(row => [row.dataset.key, row.getBoundingClientRect()]));
    const search = main.querySelector('.list-filter input')?.value ?? '';
    version = page.querySelector('[data-programme-watch]').dataset.programmeWatch;
    main.replaceChildren(...page.getElementById('main').childNodes);
    enableConfirmations(main);
    const box = main.querySelector('.list-filter input');
    if (box) box.value = search;
    filterList();
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const css = getComputedStyle(document.documentElement);
    const timing = { duration: parseFloat(css.getPropertyValue('--motion-slow')), easing: css.getPropertyValue('--ease').trim() };
    for (const row of rows()) {
      const from = before.get(row.dataset.key);
      const to = row.getBoundingClientRect();
      if (!from) row.animate({ opacity: [0, 1] }, timing);
      else if (from.x !== to.x || from.y !== to.y) row.animate({ translate: [`${from.x - to.x}px ${from.y - to.y}px`, '0 0'] }, timing);
    }
  }

  // The programme page in an answer, or null when the session ended or the programme was taken away.
  async function read(response) {
    if (!response.ok) {
      if ([400, 401, 403, 404].includes(response.status)) return null;
      throw new Error();
    }
    const page = new DOMParser().parseFromString(await response.text(), 'text/html');
    return page.querySelector('[data-programme-watch]') ? page : null;
  }

  main.addEventListener('input', event => { if (event.target.name) edited = true; });

  async function send(address, body, key) {
    sending++;
    try {
      const page = await read(await fetch(address, { method: 'POST', body, ...visit }));
      if (!page) return location.reload();
      // The message goes to the corner. At the top it would push the list down.
      const notice = page.querySelector('#main > .notice[role]');
      notice?.remove();
      replace(page);
      if (notice?.classList.contains('notice-error')) notify(notice.textContent.trim());
      main.querySelector('[data-key="' + key + '"] button')?.focus({ preventScroll: true });
    } catch {
      notify('Not saved. Check the connection and try again.');
      main.querySelector('[data-key="' + key + '"] button')?.removeAttribute('disabled');
    } finally {
      sending--;
    }
  }

  document.addEventListener('submit', event => {
    const form = event.target;
    if (!form.matches('[data-in-place]')) return;
    event.preventDefault();
    const body = new URLSearchParams(new FormData(form));
    const key = form.closest('[data-key]').dataset.key;
    form.querySelector('button').disabled = true;
    queue = queue.then(() => send(form.action, body, key));
  });

  async function refresh() {
    if (document.hidden || sending || question.open) return;
    const seen = version;
    try {
      const response = await fetch(location.href, { cache: 'no-store', ...visit });
      const page = response.redirected ? null : await read(response);
      if (sending || version !== seen) return; // A check-in was quicker and already shows a newer page.
      if (!page) return location.reload();
      const next = page.querySelector('[data-programme-watch]');
      if (next.dataset.programmeWatch === version) return;
      if (edited || main.querySelector('form:focus-within select')) {
        if (!main.querySelector('[data-refresh]')) {
          const link = document.createElement('a');
          link.dataset.refresh = '';
          link.className = 'notice';
          link.href = location.pathname + location.search;
          link.textContent = 'This page has changed. Reload to see it and discard what you have not saved.';
          main.prepend(link);
        }
        return;
      }
      replace(page);
      notify(next.dataset.summary);
    } catch {
      notify('Could not refresh. Trying again shortly.');
    }
  }
  setInterval(refresh, 8000);
  document.addEventListener('visibilitychange', refresh);
}

// On a phone the menu is one sliding row. Bring the open section into view.
(function () {
    const menu = document.querySelector(".admin-side nav");
    const open = menu?.querySelector(".on");
    if (!open) return;
    // The labels change width when their font arrives. Part of the entry before it shows that the row slides.
    const show = () => { menu.scrollLeft = open.offsetLeft - menu.offsetLeft - 40; };
    show();
    document.fonts.ready.then(show);
})();

// Keep errors inline. Only an acknowledged write gets a dismissible toast.
const flash = document.querySelector('#main > [data-success]');
if (flash) {
  const dismiss = document.createElement('button');
  dismiss.type = 'button';
  dismiss.textContent = 'Dismiss';
  flash.className = 'flash-toast';
  flash.append(dismiss);
  let timer;
  function pause() { clearTimeout(timer); }
  function hide() { pause(); flash.remove(); }
  function resume() {
    pause();
    if (!flash.matches(':hover, :focus-within')) timer = setTimeout(hide, 7500);
  }
  dismiss.addEventListener('click', hide);
  flash.addEventListener('mouseenter', pause);
  flash.addEventListener('mouseleave', resume);
  flash.addEventListener('focusin', pause);
  flash.addEventListener('focusout', () => setTimeout(resume));
  resume();
}
