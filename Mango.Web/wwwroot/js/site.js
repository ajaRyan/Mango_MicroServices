// Morph v6 lightweight interactions: mobile drawer & dropdown menus
document.addEventListener('DOMContentLoaded', () => {
    // Mobile navbar drawer toggle
    document.querySelectorAll('[data-nav-drawer-toggle]').forEach((btn) => {
        const targetId = btn.getAttribute('data-nav-drawer-toggle');
        const drawer = targetId ? document.getElementById(targetId) : null;
        if (!drawer) return;

        const openDrawer = () => {
            drawer.setAttribute('open', '');
            btn.setAttribute('aria-expanded', 'true');
        };

        const closeDrawer = () => {
            drawer.removeAttribute('open');
            btn.setAttribute('aria-expanded', 'false');
        };

        btn.addEventListener('click', () => {
            if (drawer.hasAttribute('open')) {
                closeDrawer();
            } else {
                openDrawer();
            }
        });

        drawer.querySelectorAll('[data-nav-drawer-close]').forEach((closeBtn) => {
            closeBtn.addEventListener('click', closeDrawer);
        });

        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && drawer.hasAttribute('open')) {
                closeDrawer();
            }
        });
    });

    // Dropdown .menu toggle
    const closeAllMenus = (except) => {
        document.querySelectorAll('.menu.show').forEach((menu) => {
            if (menu !== except) {
                menu.classList.remove('show');
                const trigger = menu.parentElement?.querySelector('[data-menu-toggle]');
                if (trigger) trigger.setAttribute('aria-expanded', 'false');
            }
        });
    };

    document.querySelectorAll('[data-menu-toggle]').forEach((toggle) => {
        const menu = toggle.parentElement?.querySelector('.menu');
        if (!menu) return;

        toggle.addEventListener('click', (e) => {
            e.stopPropagation();
            const isOpen = menu.classList.contains('show');
            closeAllMenus(menu);
            if (!isOpen) {
                menu.classList.add('show');
                toggle.setAttribute('aria-expanded', 'true');
            } else {
                menu.classList.remove('show');
                toggle.setAttribute('aria-expanded', 'false');
            }
        });
    });

    document.addEventListener('click', () => closeAllMenus(null));
    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') closeAllMenus(null);
    });
});
