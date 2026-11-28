/* ==========================================================================
   Live fleet page. Renders the fleet JSON (embedded on first load, then
   /BusTrips/FleetData every 15 s) into the KPIs, the OpenStreetMap map and the
   bus table. Only good GPS fixes come from the server, so every marker is a
   trusted position; stale positions are drawn in amber with their age.
   ========================================================================== */
(function () {
  'use strict';

  var LABELS = {
    MedicalEmergency: 'Medical emergency', Medical: 'Medical emergency', Accident: 'Accident', VehicleBreakdown: 'Vehicle breakdown',
    StudentSafety: 'Student safety issue', Security: 'Security incident', Other: 'Other emergency'
  };

  function $(sel) { return document.querySelector(sel); }
  function esc(v) {
    return String(v == null ? '' : v).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
  function age(s) {
    if (s == null) return '';
    if (s < 10) return 'just now';
    if (s < 90) return Math.round(s) + ' s ago';
    return Math.round(s / 60) + ' min ago';
  }
  function time(iso) {
    return iso ? new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '';
  }
  function badge(cls, text) {
    return '<span class="cg-badge cg-badge--' + cls + '"><span class="cg-badge__dot"></span>' + esc(text) + '</span>';
  }

  var mapEl = document.getElementById('fleetMap');
  var map = null, layer = null, fitted = false;
  if (mapEl && window.L) {
    map = L.map(mapEl, { scrollWheelZoom: false }).setView([21.17, 72.83], 12);
    L.tileLayer(mapEl.getAttribute('data-tile-url'), {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
    }).addTo(map);
    layer = L.layerGroup().addTo(map);
  }

  function gpsBadge(g) {
    if (!g) return badge('neutral', 'No trip');
    if (g.status === 'Live') return badge('success', 'Live');
    if (g.status === 'Stale') return badge('warning', 'Stale');
    return badge('danger', 'No GPS yet');
  }

  function tripCell(t) {
    if (!t) return '<span class="cg-text-sm">No trip</span>';
    var dir = t.direction === 'FromSchool' ? 'Afternoon' : 'Morning';
    var state = t.state === 'Paused' ? badge('warning', 'Paused') : badge('success', 'Active');
    return '<a href="/BusTrips/Trip/' + t.tripId + '">' + dir + '</a> ' + state +
      '<div class="cg-text-sm">since ' + esc(time(t.startedAt)) +
      (t.awaitingFace ? ' &middot; ' + t.awaitingFace + ' awaiting face' : '') +
      (t.refused ? ' &middot; ' + t.refused + ' refused' : '') + '</div>';
  }

  function render(data) {
    if (!data) return;
    var t = data.totals;
    var set = function (k, v) { var e = document.querySelector('[data-kpi="' + k + '"]'); if (e) e.textContent = v; };
    set('trips', t.activeTrips + (t.pausedTrips ? ' (+' + t.pausedTrips + ' paused)' : ''));
    set('onboard', t.studentsOnBoard);
    set('gpsLive', t.gpsLive);
    set('gpsProblem', t.gpsStale + t.gpsNoData);
    set('emergencies', t.openEmergencies);
    set('discrepancies', t.unresolvedDiscrepancies);

    var em = $('[data-fleet-emergencies]');
    em.innerHTML = data.openEmergencies.length
      ? '<div class="cg-alert cg-alert--danger" role="alert" data-fleet-emergency-alert><div class="cg-alert__body"><strong>' +
        data.openEmergencies.length + ' open emergenc' + (data.openEmergencies.length === 1 ? 'y' : 'ies') + ':</strong> ' +
        data.openEmergencies.map(function (e) { return esc(LABELS[e.type] || e.type) + ' on bus ' + esc(e.busNumber) + ' (' + esc(time(e.receivedAt)) + ')'; }).join('; ') +
        ' &middot; <a href="/BusTrips/Emergencies">Open emergencies</a></div></div>'
      : '';

    $('[data-fleet-rows]').innerHTML = data.buses.map(function (b) {
      var g = b.gps;
      var pos = g && g.latitude != null
        ? '<span class="cg-mono">' + g.latitude.toFixed(5) + ', ' + g.longitude.toFixed(5) + '</span><div class="cg-text-sm">' + esc(age(g.ageSeconds)) +
          (g.speedKmh != null ? ' &middot; ' + Math.round(g.speedKmh) + ' km/h' : '') + (g.suspiciousPoints ? ' &middot; ' + g.suspiciousPoints + ' suspicious' : '') + '</div>'
        : '—';
      return '<tr data-fleet-bus="' + b.busId + '">' +
        '<td><a href="/Transportation/Bus/' + b.busId + '">Bus ' + esc(b.busNumber) + '</a>' +
          (b.openEmergencyId ? ' ' + badge('danger', 'Emergency') : '') +
          '<div class="cg-text-sm">' + esc(b.registrationNumber || '') + (b.busStatus !== 'Active' ? ' ' + esc(b.busStatus) : '') + '</div></td>' +
        '<td>' + esc(b.driverName || '—') + (b.driverPhone ? '<div class="cg-text-sm"><a href="tel:' + esc(b.driverPhone) + '">' + esc(b.driverPhone) + '</a></div>' : '') + '</td>' +
        '<td>' + esc(b.routeName || '—') + '</td>' +
        '<td>' + tripCell(b.trip) + '</td>' +
        '<td>' + (b.trip ? b.trip.onBoard + ' <span class="cg-text-sm">of ' + b.assignedStudents + '</span>' : '<span class="cg-text-sm">' + b.assignedStudents + ' assigned</span>') + '</td>' +
        '<td>' + gpsBadge(g) + '</td>' +
        '<td>' + pos + '</td></tr>';
    }).join('') || '<tr><td colspan="7">No buses in service.</td></tr>';

    if (layer) {
      layer.clearLayers();
      var points = [];
      data.buses.forEach(function (b) {
        var g = b.gps;
        if (!g || g.latitude == null) return;
        var color = b.openEmergencyId ? '#DC2626' : g.status === 'Live' ? '#12A15E' : '#E49A2E';
        var icon = L.divIcon({
          className: '',
          html: '<div style="background:' + color + ';color:#fff;border:2px solid #fff;border-radius:14px;padding:2px 8px;font:600 12px/18px system-ui;box-shadow:0 1px 4px rgba(0,0,0,.35);white-space:nowrap">' + esc(b.busNumber) + '</div>',
          iconSize: null
        });
        var ll = [g.latitude, g.longitude];
        points.push(ll);
        L.marker(ll, { icon: icon, title: 'Bus ' + b.busNumber, keyboard: true }).addTo(layer).bindPopup(
          '<strong>Bus ' + esc(b.busNumber) + '</strong><br>' + esc(b.driverName || '') + '<br>' +
          (b.trip ? b.trip.onBoard + ' on board' : '') + '<br>' + esc(age(g.ageSeconds)) +
          (g.accuracyMeters != null ? ' &middot; &plusmn;' + Math.round(g.accuracyMeters) + ' m' : '') +
          (b.trip ? '<br><a href="/BusTrips/Trip/' + b.trip.tripId + '">Open trip</a>' : ''));
      });
      $('[data-fleet-nomap]').hidden = points.length > 0;
      if (points.length && !fitted) {
        map.fitBounds(points, { padding: [40, 40], maxZoom: 15 });
        fitted = true;
      }
    }

    var u = $('[data-fleet-updated]');
    if (u) u.textContent = 'Updated ' + time(data.generatedAt);
  }

  var initial = document.getElementById('fleetData');
  try { render(JSON.parse(initial.textContent)); } catch (e) { /* the table rendered by the server stays */ }

  function refresh() {
    fetch('/BusTrips/FleetData', { headers: { 'Accept': 'application/json' }, cache: 'no-store' })
      .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
      .then(function (d) { $('[data-fleet-error]').hidden = true; render(d); })
      .catch(function () { $('[data-fleet-error]').hidden = false; });
  }
  setInterval(refresh, 15000);
})();
