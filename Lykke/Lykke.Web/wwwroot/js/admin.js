// Asks before a row is removed.
document.addEventListener("click", function (e) {
  var b = e.target.closest("[data-confirm]");
  if (b && !confirm(b.getAttribute("data-confirm"))) e.preventDefault();
});
