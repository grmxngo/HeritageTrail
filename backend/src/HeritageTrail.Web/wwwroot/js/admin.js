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
