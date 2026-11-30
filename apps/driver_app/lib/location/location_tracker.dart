import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/foundation.dart';

import '../core/api_client.dart';
import 'location_source.dart';

enum GpsStatus {
  /// No trip is being tracked.
  off,

  /// Location permission is missing (or was refused for good: open the settings).
  permissionNeeded,

  /// Location services are switched off on the phone.
  serviceDisabled,

  /// Tracking, waiting for the first fix.
  acquiring,

  /// Fixes are arriving.
  live,

  /// No new fix for longer than [LocationTracker.staleAfter].
  stale,

  /// Fixes are waiting because the last upload failed (no connection or server error).
  uploadFailing,
}

/// Records the bus position for one open trip and sends it to the server.
///
/// Keeps a fix when 10 s have passed or the bus moved 25 m since the last kept fix. Fixes keep the phone's own
/// timestamps and wait in memory until the server has taken them: a failed upload keeps them for the next try.
/// The server judges every fix (accuracy, impossible jumps, clock); this class never invents or adjusts a position.
class LocationTracker extends ChangeNotifier {
  LocationTracker({
    required this.source,
    required this.upload,
    DateTime Function()? now,
    this.autoUpload = true,
    this.uploadEvery = const Duration(seconds: 30),
    this.minInterval = const Duration(seconds: 10),
    this.minDistanceMeters = 25,
    this.staleAfter = const Duration(seconds: 60),
    this.maxWaiting = 5000,
  }) : _now = now ?? DateTime.now;

  final LocationSource source;
  final Future<void> Function(int tripId, List<GpsFix> fixes) upload;
  final DateTime Function() _now;
  final bool autoUpload;
  final Duration uploadEvery;
  final Duration minInterval;
  final double minDistanceMeters;
  final Duration staleAfter;

  /// Upper bound on fixes held in memory (about 14 hours at one fix every 10 s). Oldest are dropped beyond it, and
  /// the driver is told how many.
  final int maxWaiting;

  static const batchSize = 100;

  GpsStatus status = GpsStatus.off;
  GpsFix? lastFix;
  String? lastError;
  bool backgroundAllowed = true;
  int? tripId;
  DateTime? lastUploadAt;

  final List<GpsFix> _waiting = [];
  StreamSubscription<GpsFix>? _sub;
  Timer? _timer;
  bool _uploadFailing = false;
  bool _flushing = false;
  int _droppedForSpace = 0;

  int get waiting => _waiting.length;
  bool get running => tripId != null && _sub != null;

  Future<void> start(int trip) async {
    if (running && tripId == trip) return;
    await _halt();
    lastError = null;
    final access = await source.ensureAccess();
    switch (access) {
      case LocationAccess.denied:
      case LocationAccess.deniedForever:
        _set(GpsStatus.permissionNeeded);
        return;
      case LocationAccess.serviceDisabled:
        _set(GpsStatus.serviceDisabled);
        return;
      case LocationAccess.granted:
      case LocationAccess.foregroundOnly:
        break;
    }
    backgroundAllowed = access == LocationAccess.granted;
    tripId = trip;
    _sub = source.start().listen(_onFix, onError: (Object e) {
      lastError = 'GPS error: $e';
      refresh();
    });
    if (autoUpload) {
      _timer = Timer.periodic(uploadEvery, (_) => flush());
    }
    refresh();
  }

  void _onFix(GpsFix f) {
    final prev = _waiting.isNotEmpty ? _waiting.last : lastFix;
    if (prev != null) {
      if (!f.recordedAt.isAfter(prev.recordedAt)) return; // out of order or repeated
      final elapsed = f.recordedAt.difference(prev.recordedAt);
      if (elapsed < minInterval && _distanceMeters(prev, f) < minDistanceMeters) return;
    }
    _waiting.add(f);
    if (_waiting.length > maxWaiting) {
      _waiting.removeAt(0);
      _droppedForSpace++;
      lastError = '$_droppedForSpace old location fixes could not be kept while offline.';
    }
    lastFix = f;
    refresh();
  }

  /// Sends waiting fixes in batches of [batchSize], oldest first, until none are left or an upload fails.
  Future<void> flush() async {
    final trip = tripId;
    if (trip == null || _flushing) return;
    _flushing = true;
    try {
      while (_waiting.isNotEmpty) {
        final batch = _waiting.take(batchSize).toList();
        try {
          await upload(trip, batch);
        } on ApiException catch (e) {
          if (e.isOffline || e.statusCode >= 500 || e.statusCode == 429 || e.statusCode == 401) {
            _uploadFailing = true;
            lastError = e.message;
          } else {
            // The server will not take fixes for this trip any more (ended, not ours).
            lastError = '${e.message} ${_waiting.length} location fixes were not sent.';
            _waiting.clear();
            await _halt(keepError: true);
          }
          refresh();
          return;
        }
        // The server answered for every fix in the batch (stored, duplicate or refused with a reason).
        _waiting.removeRange(0, batch.length);
        _uploadFailing = false;
        lastUploadAt = _now();
      }
      refresh();
    } finally {
      _flushing = false;
    }
  }

  /// Sends what is waiting, then stops the GPS. Call before ending the trip.
  Future<void> stop() async {
    await flush();
    await _halt(keepError: true);
  }

  Future<void> _halt({bool keepError = false}) async {
    _timer?.cancel();
    _timer = null;
    await _sub?.cancel();
    final wasRunning = _sub != null;
    _sub = null;
    if (wasRunning) await source.stop();
    tripId = null;
    lastFix = null;
    _uploadFailing = false;
    if (!keepError) lastError = null;
    _set(GpsStatus.off);
  }

  /// Recomputes the status (also used for the stale check between fixes).
  void refresh() {
    if (!running) {
      _set(status == GpsStatus.permissionNeeded || status == GpsStatus.serviceDisabled ? status : GpsStatus.off);
      return;
    }
    final f = lastFix;
    _set(_uploadFailing && _waiting.isNotEmpty
        ? GpsStatus.uploadFailing
        : f == null
            ? GpsStatus.acquiring
            : _now().difference(f.recordedAt) > staleAfter
                ? GpsStatus.stale
                : GpsStatus.live);
  }

  void _set(GpsStatus s) {
    status = s;
    notifyListeners();
  }

  static double _distanceMeters(GpsFix a, GpsFix b) {
    const r = 6371008.8;
    double rad(double d) => d * math.pi / 180;
    final dLat = rad(b.latitude - a.latitude);
    final dLon = rad(b.longitude - a.longitude);
    final h = math.sin(dLat / 2) * math.sin(dLat / 2) +
        math.cos(rad(a.latitude)) * math.cos(rad(b.latitude)) * math.sin(dLon / 2) * math.sin(dLon / 2);
    return 2 * r * math.asin(math.min(1, math.sqrt(h)));
  }

  @override
  void dispose() {
    _timer?.cancel();
    _sub?.cancel();
    super.dispose();
  }
}
