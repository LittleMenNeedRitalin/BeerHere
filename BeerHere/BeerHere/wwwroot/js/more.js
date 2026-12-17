// The "Mer" menu is a <details>: close it when a link in it is used, when something else is tapped, and on Escape.
(function () {
    function openMenus() { return document.querySelectorAll("details.more[open]"); }
    function closeAll(except) { openMenus().forEach(function (d) { if (d !== except) d.removeAttribute("open"); }); }
    document.addEventListener("click", function (e) {
        var inside = e.target.closest && e.target.closest("details.more");
        if (inside && e.target.closest(".more__panel a")) { inside.removeAttribute("open"); return; }
        closeAll(inside);
    });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape") closeAll(null); });
    // Opening one of the two menus (top bar / tab bar) closes the other.
    document.addEventListener("toggle", function (e) { if (e.target.matches && e.target.matches("details.more[open]")) closeAll(e.target); }, true);
})();
