const menuButton = document.querySelector('.mobile-menu')
const sidebar = document.getElementById('workspace-menu')
if (menuButton && sidebar) {
    function setOpen(open) {
        sidebar.classList.toggle('open', open)
        menuButton.setAttribute('aria-expanded', String(open))
    }
    menuButton.addEventListener('click', () => setOpen(!sidebar.classList.contains('open')))
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && sidebar.classList.contains('open')) {
            setOpen(false)
            menuButton.focus()
        }
    })
}
