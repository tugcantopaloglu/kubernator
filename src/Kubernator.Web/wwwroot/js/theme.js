(() => {
    const root = document.documentElement;
    const storageKey = "kubernator.theme";
    const scheme = matchMedia("(prefers-color-scheme: dark)");

    function applyTheme() {
        let theme;
        try { theme = localStorage.getItem(storageKey); } catch {}
        root.dataset.theme = theme === "light" || theme === "dark" ? theme : scheme.matches ? "dark" : "light";
    }

    function setMenu(button, open) {
        button.setAttribute("aria-expanded", String(open));
        button.setAttribute("aria-label", open ? "Close navigation" : "Open navigation");
    }

    applyTheme();
    window.Blazor?.addEventListener("enhancedload", applyTheme);
    scheme.addEventListener("change", applyTheme);
    document.addEventListener("click", event => {
        const target = event.target;
        if (!(target instanceof Element)) return;
        if (target.closest("[data-theme-toggle]")) {
            const next = root.dataset.theme === "dark" ? "light" : "dark";
            root.dataset.theme = next;
            try { localStorage.setItem(storageKey, next); } catch {}
        }
        const menu = document.querySelector("[data-nav-toggle]");
        if (menu && target.closest("[data-nav-toggle]")) {
            setMenu(menu, menu.getAttribute("aria-expanded") !== "true");
            if (menu.getAttribute("aria-expanded") === "true") document.querySelector(".nav-scroll a")?.focus();
        } else if (menu && (target.closest(".nav-item") || !target.closest(".sidebar"))) {
            setMenu(menu, false);
        }
        const account = document.querySelector(".account-menu[open]");
        if (account && !account.contains(target)) account.open = false;
    });
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape") return;
        const account = document.querySelector(".account-menu[open]");
        if (account) {
            account.open = false;
            account.querySelector("summary").focus();
        }
        const menu = document.querySelector('[data-nav-toggle][aria-expanded="true"]');
        if (menu) { setMenu(menu, false); menu.focus(); }
    });
})();
