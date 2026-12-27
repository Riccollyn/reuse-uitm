// Forms with data-confirm ask before submitting.
document.addEventListener('submit', event => {
    const message = event.target.dataset.confirm
    if (message && !window.confirm(message)) event.preventDefault()
})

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
