// Mango.Web lightweight UI interactions: promo bar, mobile drawer, dropdown menus, and quantity steppers
document.addEventListener('DOMContentLoaded', () => {
    // Dismissible promo bar
    const promoBar = document.getElementById('promoBar');
    const promoClose = document.getElementById('promoBarClose');
    if (promoBar && promoClose) {
        if (sessionStorage.getItem('mango_promo_dismissed') === '1') {
            promoBar.hidden = true;
        }
        promoClose.addEventListener('click', () => {
            promoBar.hidden = true;
            sessionStorage.setItem('mango_promo_dismissed', '1');
        });
    }

    // Mobile navbar drawer toggle
    document.querySelectorAll('[data-nav-drawer-toggle]').forEach((btn) => {
        const targetId = btn.getAttribute('data-nav-drawer-toggle');
        const drawer = targetId ? document.getElementById(targetId) : null;
        const backdrop = targetId ? document.getElementById(`${targetId}Backdrop`) : null;
        if (!drawer) return;

        const openDrawer = () => {
            drawer.classList.add('open');
            drawer.setAttribute('aria-hidden', 'false');
            btn.setAttribute('aria-expanded', 'true');
            if (backdrop) {
                backdrop.hidden = false;
                backdrop.classList.add('open');
            }
        };

        const closeDrawer = () => {
            drawer.classList.remove('open');
            drawer.setAttribute('aria-hidden', 'true');
            btn.setAttribute('aria-expanded', 'false');
            if (backdrop) {
                backdrop.classList.remove('open');
                backdrop.hidden = true;
            }
        };

        btn.addEventListener('click', () => {
            if (drawer.classList.contains('open')) {
                closeDrawer();
            } else {
                openDrawer();
            }
        });

        drawer.querySelectorAll('[data-nav-drawer-close]').forEach((closeBtn) => {
            closeBtn.addEventListener('click', closeDrawer);
        });

        if (backdrop) {
            backdrop.addEventListener('click', closeDrawer);
        }

        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && drawer.classList.contains('open')) {
                closeDrawer();
                btn.focus();
            }
        });
    });

    // Dropdown .nav-dropdown-menu toggle
    const closeAllMenus = (except) => {
        document.querySelectorAll('.nav-dropdown-menu.show').forEach((menu) => {
            if (menu !== except) {
                menu.classList.remove('show');
                const trigger = menu.parentElement?.querySelector('[data-menu-toggle]');
                if (trigger) trigger.setAttribute('aria-expanded', 'false');
            }
        });
    };

    document.querySelectorAll('[data-menu-toggle]').forEach((toggle) => {
        const menu = toggle.parentElement?.querySelector('.nav-dropdown-menu');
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

    // Quantity steppers
    document.querySelectorAll('[data-qty-stepper]').forEach((stepper) => {
        const input = stepper.querySelector('input');
        const decBtn = stepper.querySelector('[data-qty-dec]');
        const incBtn = stepper.querySelector('[data-qty-inc]');
        if (!input || !decBtn || !incBtn) return;

        const min = parseInt(input.getAttribute('min') || '1', 10);
        const max = parseInt(input.getAttribute('max') || '999', 10);

        const clamp = (val) => Math.max(min, Math.min(max, isNaN(val) ? min : val));

        decBtn.addEventListener('click', () => {
            input.value = clamp(parseInt(input.value, 10) - 1);
            input.dispatchEvent(new Event('change', { bubbles: true }));
        });

        incBtn.addEventListener('click', () => {
            input.value = clamp(parseInt(input.value, 10) + 1);
            input.dispatchEvent(new Event('change', { bubbles: true }));
        });
    });

    // Submit loading state for forms with data-loading-form
    document.querySelectorAll('form[data-loading-form]').forEach((form) => {
        form.addEventListener('submit', () => {
            if (typeof $ !== 'undefined' && $.fn && $.fn.valid && !$(form).valid()) {
                return;
            }
            const submitBtn = form.querySelector('button[type="submit"]:not([formaction]), input[type="submit"]');
            if (submitBtn && !submitBtn.disabled) {
                submitBtn.setAttribute('aria-busy', 'true');
            }
        });
    });
});
