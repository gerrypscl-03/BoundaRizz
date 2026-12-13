// Ask before destructive actions, and block accidental double submits.
document.addEventListener('submit', e => {
  const form = e.target;
  const message = e.submitter?.dataset.confirm || form.dataset.confirm;
  if (message && !window.confirm(message)) { e.preventDefault(); return; }
  if (form.method === 'post') {
    if (form.dataset.sent) { e.preventDefault(); return; }
    form.dataset.sent = '1';
  }
});
window.addEventListener('pageshow', () => document.querySelectorAll('form[data-sent]').forEach(f => delete f.dataset.sent));
// Filter forms reload as soon as a choice changes.
document.querySelectorAll('form[data-auto]').forEach(f => f.addEventListener('change', () => f.requestSubmit()));
