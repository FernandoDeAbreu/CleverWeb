const menu = document.getElementById('app-menu');
const menuButton = document.querySelector('[data-menu-open]');

if (menu && menuButton) {
    menuButton.addEventListener('click', () => {
        menu.showModal();
        menuButton.setAttribute('aria-expanded', 'true');
    });

    menu.addEventListener('close', () => {
        menuButton.setAttribute('aria-expanded', 'false');
    });

    menu.addEventListener('click', event => {
        if (event.target === menu) {
            const bounds = menu.getBoundingClientRect();
            if (event.clientX < bounds.left || event.clientX > bounds.right ||
                event.clientY < bounds.top || event.clientY > bounds.bottom) {
                menu.close();
            }
        }
    });

    const desktop = matchMedia('(min-width: 992px)');
    desktop.addEventListener('change', event => {
        if (event.matches && menu.open) {
            menu.close();
        }
    });
}
