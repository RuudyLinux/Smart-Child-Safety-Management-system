import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';
import 'package:provider/provider.dart';

import '../../core/formatters.dart';
import '../../core/theme.dart';
import '../../models/bus_live.dart';
import '../../providers/auth_provider.dart';
import '../../widgets/cg_ui.dart';

/// Map tiles. Defaults to the public OpenStreetMap servers, which have a fair-use policy: a school with many
/// guardians should point this at its own or a commercial OSM tile provider with --dart-define=MAP_TILE_URL=...
const String mapTileUrl = String.fromEnvironment('MAP_TILE_URL', defaultValue: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png');

/// Live view of the child's own bus: map with the bus and the route's stops, the trip, the last update time and an
/// arrival estimate for the child's stop when the server has enough recent data. Refreshes every 15 s while open.
class BusLiveScreen extends StatefulWidget {
  final int studentId;
  final String studentName;
  const BusLiveScreen({required this.studentId, required this.studentName, super.key});

  @override
  State<BusLiveScreen> createState() => _BusLiveScreenState();
}

class _BusLiveScreenState extends State<BusLiveScreen> {
  BusLive? _live;
  String? _error;
  Timer? _timer;
  final _map = MapController();
  bool _followBus = true;

  @override
  void initState() {
    super.initState();
    _load();
    _timer = Timer.periodic(const Duration(seconds: 15), (_) => _load());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final live = await context.read<AuthProvider>().api.getBusLive(widget.studentId);
      if (!mounted) return;
      setState(() {
        _live = live;
        _error = null;
      });
      final g = live.gps;
      if (_followBus && g != null && g.hasPosition) {
        try {
          _map.move(LatLng(g.latitude!, g.longitude!), _map.camera.zoom);
        } catch (_) {
          // The map is not on screen yet.
        }
      }
    } catch (e) {
      if (mounted) setState(() => _error = 'Could not load the bus position. Pull to retry.');
    }
  }

  @override
  Widget build(BuildContext context) {
    final live = _live;
    return Scaffold(
      appBar: AppBar(title: Text('${widget.studentName} · Live bus')),
      body: live == null
          ? Center(child: _error == null ? const CircularProgressIndicator() : Text(_error!))
          : RefreshIndicator(
              onRefresh: _load,
              child: ListView(padding: const EdgeInsets.all(CgSpace.md), children: [
                if (_error != null) CgAlert(tone: CgTone.warning, title: _error!),
                BusLiveSummary(live: live),
                const SizedBox(height: CgSpace.md),
                if (live.hasBus && _hasAnyPosition(live)) _mapCard(live),
                if (live.hasBus && live.stops.isNotEmpty) _stopsCard(live),
              ]),
            ),
    );
  }

  bool _hasAnyPosition(BusLive l) => (l.gps?.hasPosition ?? false) || l.stops.any((s) => s.hasPosition);

  Widget _mapCard(BusLive l) {
    final g = l.gps;
    final stopPoints = [for (final s in l.stops) if (s.hasPosition) LatLng(s.latitude!, s.longitude!)];
    final bus = g != null && g.hasPosition ? LatLng(g.latitude!, g.longitude!) : null;
    final center = bus ?? stopPoints.first;
    return CgCard(
      title: 'Map',
      trailing: bus == null
          ? null
          : TextButton.icon(
              onPressed: () {
                setState(() => _followBus = true);
                _map.move(bus, _map.camera.zoom);
              },
              icon: const Icon(Icons.my_location, size: 18),
              label: const Text('Centre bus'),
            ),
      child: SizedBox(
        height: 340,
        child: ClipRRect(
          borderRadius: BorderRadius.circular(12),
          child: FlutterMap(
            mapController: _map,
            options: MapOptions(
              initialCenter: center,
              initialZoom: 14,
              onPositionChanged: (_, hasGesture) {
                if (hasGesture && _followBus) setState(() => _followBus = false);
              },
            ),
            children: [
              TileLayer(urlTemplate: mapTileUrl, userAgentPackageName: 'com.childguard.guardian_app'),
              if (stopPoints.length > 1)
                PolylineLayer(polylines: [Polyline(points: stopPoints, color: CgColors.primary.withValues(alpha: 0.5), strokeWidth: 4)]),
              MarkerLayer(markers: [
                for (final s in l.stops)
                  if (s.hasPosition)
                    Marker(
                      point: LatLng(s.latitude!, s.longitude!),
                      width: 34,
                      height: 34,
                      child: Tooltip(
                        message: s.name,
                        child: Icon(
                          s.isSchool ? Icons.school : (s.isPickup || s.isDrop ? Icons.home : Icons.circle),
                          color: s.isPickup || s.isDrop ? CgColors.lavender : (s.isSchool ? CgColors.successText : CgColors.textMuted),
                          size: s.isPickup || s.isDrop || s.isSchool ? 30 : 14,
                        ),
                      ),
                    ),
                if (bus != null)
                  Marker(
                    point: bus,
                    width: 44,
                    height: 44,
                    child: Container(
                      decoration: BoxDecoration(
                        color: g!.status == LiveGpsStatus.live ? CgColors.primary : CgColors.warningAccent,
                        shape: BoxShape.circle,
                        border: Border.all(color: Colors.white, width: 3),
                        boxShadow: const [BoxShadow(blurRadius: 6, color: Colors.black26)],
                      ),
                      child: const Icon(Icons.directions_bus, color: Colors.white, size: 22),
                    ),
                  ),
              ]),
              const RichAttributionWidget(attributions: [TextSourceAttribution('OpenStreetMap contributors')]),
            ],
          ),
        ),
      ),
    );
  }

  Widget _stopsCard(BusLive l) => CgCard(
        title: 'Route stops',
        subtitle: l.routeName,
        child: Column(children: [
          for (final s in l.stops)
            ListTile(
              dense: true,
              contentPadding: EdgeInsets.zero,
              leading: Icon(s.isSchool ? Icons.school_outlined : Icons.place_outlined,
                  color: s.isPickup || s.isDrop ? CgColors.lavender : CgColors.textMuted),
              title: Text('${s.sequence}. ${s.name}'),
              subtitle: s.isPickup || s.isDrop
                  ? Text([if (s.isPickup) 'Pickup stop', if (s.isDrop) 'Drop-off stop'].join(' · '),
                      style: const TextStyle(color: CgColors.guardianText, fontWeight: FontWeight.w600))
                  : null,
            ),
        ]),
      );
}

/// Status, trip, last update and arrival estimate. Separate from the map so it can be tested without tiles.
class BusLiveSummary extends StatelessWidget {
  final BusLive live;
  const BusLiveSummary({required this.live, super.key});

  @override
  Widget build(BuildContext context) {
    final g = live.gps;
    final t = live.trip;
    final (tone, icon) = !live.hasBus || t == null || !t.isOpen
        ? (CgTone.neutral, Icons.directions_bus_outlined)
        : g?.status == LiveGpsStatus.live
            ? (CgTone.success, Icons.gps_fixed)
            : (CgTone.warning, Icons.gps_not_fixed);
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      CgAlert(
        tone: tone,
        icon: icon,
        title: live.headline,
        message: [
          if (live.hasBus && live.busNumber != null)
            'Bus ${live.busNumber}${live.registrationNumber == null ? '' : ' (${live.registrationNumber})'}'
                '${live.driverName == null ? '' : ' · Driver ${live.driverName}'}',
          if (t != null && t.startedAt != null) 'Trip ${t.isOpen ? 'started' : 'ran'} ${CgFormat.time(t.startedAt!)}${t.endedAt == null ? '' : ' – ${CgFormat.time(t.endedAt!)}'}',
          if (g != null && g.recordedAt != null) 'Last position ${CgFormat.time(g.recordedAt!)} (${ageText(g.ageSeconds)})',
        ].join('\n'),
      ),
      const SizedBox(height: CgSpace.sm),
      CgCard(
        title: live.studentName,
        subtitle: live.studentStatusLabel,
        child: live.eta != null
            ? Row(key: const Key('eta'), children: [
                const Icon(Icons.schedule, color: CgColors.primaryDeep),
                const SizedBox(width: 8),
                Expanded(
                  child: Text('About ${live.eta!.minutes} min to ${live.eta!.stopName} (${live.eta!.distanceKm.toStringAsFixed(1)} km). This is an estimate.',
                      style: const TextStyle(fontWeight: FontWeight.w600)),
                ),
              ])
            : Text(live.etaNote ?? (live.hasBus ? 'No arrival estimate right now.' : 'Contact the school office to have a bus assigned.'),
                key: const Key('eta-note'), style: CgText.small),
      ),
    ]);
  }
}
