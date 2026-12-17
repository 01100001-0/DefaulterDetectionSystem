// Show / hide password: one delegated listener, so it keeps working across Blazor page navigations.
document.addEventListener('click', function (event) {
    const button = event.target.closest('[data-toggle-password]');
    if (!button) return;
    const input = button.parentElement.querySelector('input');
    const show = input.type === 'password';
    input.type = show ? 'text' : 'password';
    button.setAttribute('aria-pressed', String(show));
    button.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
    button.classList.toggle('is-visible', show);
});

// CNIC and phone boxes: wrong characters never appear, and CNIC dashes are added while typing (35202-1234567-1).
// The server checks everything again; this only helps the person typing.
const cnicPattern = '[1-8][0-9]{4}-[0-9]{7}-[0-9]';
function formatOf(input) {
    const kind = input.dataset.format;
    return kind === 'lookup' ? input.form.querySelector('[data-lookup-kind]').value : kind;
}
function prepare(input) {
    if (!input.dataset || !input.dataset.format) return;
    const cnic = formatOf(input) === 'cnic';
    input.maxLength = cnic ? 15 : 20;
    if (cnic) { input.pattern = cnicPattern; input.title = 'A CNIC has 13 digits, for example 35202-1234567-1. The first digit is 1 to 8.'; }
    else { input.removeAttribute('pattern'); input.removeAttribute('title'); }
}
document.addEventListener('focusin', event => prepare(event.target));
document.addEventListener('input', function (event) {
    const input = event.target;
    if (!input.dataset || !input.dataset.format) return;
    prepare(input);
    const atEnd = input.selectionStart === input.value.length;
    let value;
    if (formatOf(input) === 'cnic') {
        const d = input.value.replace(/[^0-9]/g, '').slice(0, 13);
        value = d.slice(0, 5) + (d.length > 5 ? '-' + d.slice(5, 12) : '') + (d.length > 12 ? '-' + d.slice(12) : '');
    } else {
        value = input.value.replace(/[^0-9+ ()-]/g, '').replace(/(?!^)\+/g, '');
    }
    if (value === input.value) return;
    const caret = input.selectionStart;
    input.value = value;
    if (!atEnd) input.setSelectionRange(caret, caret);
});
document.addEventListener('change', function (event) {
    if (!event.target.matches('[data-lookup-kind]')) return;
    const input = event.target.form.querySelector('[data-format=lookup]');
    input.value = '';
    input.placeholder = event.target.value === 'cnic' ? '35202-1234567-1' : '300 1234567';
    prepare(input);
    input.focus();
});
