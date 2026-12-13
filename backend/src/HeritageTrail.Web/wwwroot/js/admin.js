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
