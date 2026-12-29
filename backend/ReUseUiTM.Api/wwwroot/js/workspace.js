// Forms or buttons with data-confirm ask before submitting. A form is only ever sent once.
document.addEventListener('submit', async event => {
    const form = event.target
    const button = event.submitter
    const message = button?.dataset.confirm ?? form.dataset.confirm
    if (message && !form.dataset.confirmed) {
        event.preventDefault()
        if (await confirmAction(message, button)) {
            form.dataset.confirmed = 'true'
            form.requestSubmit(button)
            delete form.dataset.confirmed
        }
        return
    }
    if (form.method !== 'post') return
    if (form.dataset.sent) event.preventDefault()
    form.dataset.sent = 'true'
})
window.addEventListener('pageshow', () => {
    for (const form of document.querySelectorAll('form[data-sent]')) delete form.dataset.sent
})

async function confirmAction(message, button) {
    if (!window.Swal) return window.confirm(message)
    const danger = /btn-(outline-)?danger/.test(button?.className ?? '')
    // "Suspend Aina? They will be signed out." becomes a title and a line of text.
    const [, title, text] = message.match(/^(.*?\?)\s*(.*)$/s) ?? [null, message, '']
    const result = await Swal.fire({
        titleText: title, text, icon: danger ? 'warning' : 'question',
        showCancelButton: true, focusCancel: danger, reverseButtons: true, buttonsStyling: false,
        confirmButtonText: button?.textContent.trim() === 'Cancel' ? 'Yes, cancel it' : button?.textContent.trim() || 'Continue',
        cancelButtonText: 'Go back',
        customClass: { confirmButton: `btn ${danger ? 'btn-danger' : 'btn-primary'}`, cancelButton: 'btn btn-soft' }
    })
    return result.isConfirmed
}

// Eye buttons show or hide a password.
for (const button of document.querySelectorAll('[data-show-password]')) {
    button.addEventListener('click', () => {
        const input = document.getElementById(button.dataset.showPassword)
        const show = input.type === 'password'
        input.type = show ? 'text' : 'password'
        button.setAttribute('aria-pressed', show)
        button.firstElementChild.className = show ? 'bi bi-eye-slash' : 'bi bi-eye'
    })
}

// The confirm-password field must match before the form is sent.
for (const repeat of document.querySelectorAll('[data-matches]')) {
    const original = document.getElementById(repeat.dataset.matches)
    const check = () => repeat.setCustomValidity(repeat.value && repeat.value !== original.value ? 'Passwords do not match.' : '')
    repeat.addEventListener('input', check)
    original.addEventListener('input', check)
}

// Selects with data-filter-rows show only the table rows of one kind.
for (const select of document.querySelectorAll('[data-filter-rows]')) {
    const filter = () => {
        for (const row of document.querySelectorAll(`${select.dataset.filterRows} > tr`))
            row.hidden = select.value !== '' && row.dataset.kind !== select.value
    }
    select.addEventListener('change', filter)
    filter()
}

// Filter forms with data-autosubmit apply a dropdown change straight away.
document.addEventListener('change', event => {
    const form = event.target.form
    if (event.target.tagName === 'SELECT' && form && 'autosubmit' in form.dataset) form.requestSubmit()
})

// Check a chosen photo and preview it before it is uploaded.
for (const area of document.querySelectorAll('[data-photo-input]')) {
    const input = area.querySelector('input[type="file"]')
    const preview = area.querySelector('img')
    const placeholder = area.querySelector('[data-placeholder]')
    input.addEventListener('change', () => {
        const file = input.files[0]
        let problem = ''
        if (file && !input.accept.split(',').includes(file.type)) problem = 'Choose a JPEG, PNG or WebP image.'
        else if (file && file.size > Number(input.dataset.maxBytes)) problem = 'Choose a photo of 5 MB or less.'
        input.setCustomValidity(problem)
        if (problem) input.reportValidity()
        if (!file || problem) return
        URL.revokeObjectURL(preview.src)
        preview.src = URL.createObjectURL(file)
        preview.hidden = false
        placeholder.hidden = true
    })
}
