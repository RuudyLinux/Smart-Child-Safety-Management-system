/* ==========================================================================
   Bus emergency banner. Polls the AdminWeb every 20 s and shows a red banner at
   the top of every page while a driver-reported emergency is still unacknowledged.
   Fails quietly: if the API is unreachable the banner simply stays as it was.
   ========================================================================== */
(function () {
  'use strict';

  var slot = document.querySelector('[data-cg-emergency-banner]');
  if (!slot) return;

  function escapeHtml(value) {
    return String(value == null ? '' : value).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function render(data) {
    if (!data || !data.open) {
      slot.hidden = true;
      slot.innerHTML = '';
      return;
    }
    var items = (data.latest || []).map(function (e) {
      return '<li>' + escapeHtml(e.title) + ' &middot; ' + escapeHtml(e.at) + (e.driver ? ' &middot; ' + escapeHtml(e.driver) : '') + '</li>';
    }).join('');
    slot.innerHTML =
      '<div class="cg-alert cg-alert--danger" role="alert" data-emergency-open="' + data.open + '" style="margin-bottom:16px">' +
        '<div class="cg-alert__body">' +
          '<strong>' + data.open + ' bus emergenc' + (data.open === 1 ? 'y' : 'ies') + ' not yet acknowledged.</strong>' +
          '<ul style="margin:6px 0 8px 18px">' + items + '</ul>' +
          '<a class="cg-btn cg-btn--danger-soft cg-btn--sm" href="/BusTrips/Emergencies">Open emergencies</a>' +
        '</div>' +
      '</div>';
    slot.hidden = false;
  }

  function load() {
    fetch('/BusTrips/EmergencyBanner', { headers: { 'Accept': 'application/json' }, cache: 'no-store' })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (data) { if (data) render(data); })
      .catch(function () { /* keep the last state */ });
  }

  load();
  setInterval(load, 20000);
})();
