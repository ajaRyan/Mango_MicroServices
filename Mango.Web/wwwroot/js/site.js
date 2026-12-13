// Mango.Web lightweight UI interactions: promo bar, mobile floating nav, dropdown menus, and quantity steppers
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

    // Mobile floating navbar & sheets
    const floatingNav = document.getElementById('mobileFloatingNav');
    const sheetBackdrop = document.getElementById('mobileSheetBackdrop');
    if (floatingNav) {
        const defaultIdx = floatingNav.getAttribute('data-default-idx') || '0';
        const navItems = floatingNav.querySelectorAll('.mobile-floating-item');
        const sheetButtons = floatingNav.querySelectorAll('[data-floating-sheet]');
        const sheets = document.querySelectorAll('.mobile-floating-sheet');

        const setActiveIndex = (idx) => {
            floatingNav.style.setProperty('--active-idx', idx);
            navItems.forEach((item) => {
                item.classList.toggle('is-active', item.getAttribute('data-nav-idx') === String(idx));
            });
        };

        const closeAllSheets = () => {
            sheets.forEach((sheet) => {
                sheet.hidden = true;
            });
            sheetButtons.forEach((btn) => {
                btn.setAttribute('aria-expanded', 'false');
            });
            if (sheetBackdrop) {
                sheetBackdrop.hidden = true;
            }
            setActiveIndex(defaultIdx);
        };

        sheetButtons.forEach((btn) => {
            const targetId = btn.getAttribute('data-floating-sheet');
            const targetSheet = targetId ? document.getElementById(targetId) : null;
            if (!targetSheet) return;

            btn.addEventListener('click', () => {
                const isAlreadyOpen = !targetSheet.hidden;
                closeAllSheets();
                if (!isAlreadyOpen) {
                    targetSheet.hidden = false;
                    if (sheetBackdrop) {
                        sheetBackdrop.hidden = false;
                    }
                    btn.setAttribute('aria-expanded', 'true');
                    setActiveIndex(btn.getAttribute('data-nav-idx') || defaultIdx);

                    const searchInput = targetSheet.querySelector('input[type="search"]');
                    if (searchInput) {
                        searchInput.focus();
                    }
                }
            });
        });

        if (sheetBackdrop) {
            sheetBackdrop.addEventListener('click', closeAllSheets);
        }

        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape') {
                const anyOpen = Array.from(sheets).some((sheet) => !sheet.hidden);
                if (anyOpen) {
                    closeAllSheets();
                }
            }
        });
    }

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

    // Submit loading state & double-click guard for forms with data-loading-form
    document.querySelectorAll('form[data-loading-form]').forEach((form) => {
        form.addEventListener('submit', (e) => {
            if (form.dataset.submitting === 'true') {
                e.preventDefault();
                return;
            }
            if (typeof $ !== 'undefined' && $.fn && $.fn.valid && !$(form).valid()) {
                return;
            }
            form.dataset.submitting = 'true';
            const submitBtn = form.querySelector('button[type="submit"]:not([formaction]), input[type="submit"]');
            if (submitBtn && !submitBtn.disabled) {
                submitBtn.setAttribute('aria-busy', 'true');
                submitBtn.disabled = true;
            }
        });
    });
});
