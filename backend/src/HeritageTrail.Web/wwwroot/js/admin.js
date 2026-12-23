// admin.js — behaviour the admin console needs beyond plain HTML.
//
// Delete forms carry a data-confirm attribute with a question. Before such a form is sent, the admin is asked
// to confirm; choosing "Cancel" stops the submission. One listener on the document handles every form, so a
// new form only needs the attribute and no script of its own.
document.addEventListener('submit', (event) => {
  const form = event.target;
  if (form instanceof HTMLFormElement && form.dataset.confirm && !window.confirm(form.dataset.confirm)) {
    event.preventDefault();
  }
});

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

// Reuse the authorised Razor view, including its anti-forgery tokens and revision checks.
// Never replace a form someone is editing or a photo they have selected.
const programme = document.querySelector('[data-programme-watch]');
if (programme) {
  const main = document.getElementById('main');
  const toast = document.createElement('div');
  toast.className = 'programme-toast';
  toast.setAttribute('role', 'status');
  document.body.append(toast);
  let version = programme.dataset.programmeWatch;
  let edited = false;
  let loading = false;
  let hide;
  function notify(message) {
    clearTimeout(hide);
    toast.textContent = message;
    hide = setTimeout(() => { toast.textContent = ''; }, 5000);
  }
  main.addEventListener('input', () => { edited = true; });
  main.addEventListener('change', event => {
    edited = true;
    if (!event.target.matches('input[name="photo"]')) return;
    const preview = main.querySelector('.field-preview');
    const file = event.target.files[0];
    preview.hidden = true;
    if (!file || file.size > 5 * 1024 * 1024 || !['image/jpeg', 'image/png', 'image/webp'].includes(file.type)) return;
    const reader = new FileReader();
    reader.onload = () => {
      if (file !== event.target.files[0]) return;
      preview.src = reader.result;
      preview.hidden = false;
    };
    reader.readAsDataURL(file);
  });

  async function refreshProgramme() {
    if (document.hidden || loading) return;
    loading = true;
    try {
      const response = await fetch(location.href, { cache: 'no-store' });
      if (response.redirected || [401, 403, 404].includes(response.status)) {
        location.reload();
        return;
      }
      if (!response.ok) throw new Error();
      const page = new DOMParser().parseFromString(await response.text(), 'text/html');
      const next = page.querySelector('[data-programme-watch]');
      if (!next || next.dataset.programmeWatch === version) return;
      if (edited || main.querySelector('form:focus-within')) {
        if (!main.querySelector('[data-refresh]')) {
          const link = document.createElement('a');
          link.dataset.refresh = '';
          link.className = 'notice';
          link.href = location.pathname + location.search;
          link.textContent = 'Programme changed. Reload to see changes and discard unsaved edits.';
          main.prepend(link);
          notify('Programme changed. Your edits were kept.');
        }
        return;
      }
      version = next.dataset.programmeWatch;
      main.replaceChildren(...page.getElementById('main').childNodes);
      notify(next.dataset.summary);
    } catch {
      notify('Could not refresh programme data. Retrying shortly.');
    } finally {
      loading = false;
    }
  }
  setInterval(refreshProgramme, 8000);
  document.addEventListener('visibilitychange', refreshProgramme);
}
