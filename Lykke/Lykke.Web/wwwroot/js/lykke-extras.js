// The staff's notice can be closed; it stays closed for the rest of the visit, and comes back when the text changes.
(function () {
  var box = document.getElementById("lkNotice"), btn = document.getElementById("lkNoticeClose");
  if (!box || !btn) return;
  var key = "lykke-notice-closed", text = box.textContent.trim();
  try { if (sessionStorage.getItem(key) === text) box.hidden = true; } catch (e) { /* storage blocked: just show it */ }
  btn.addEventListener("click", function () {
    box.hidden = true;
    try { sessionStorage.setItem(key, text); } catch (e) { /* ignore */ }
  });
})();
