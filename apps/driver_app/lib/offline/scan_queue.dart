import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../core/api_client.dart';
import '../data/driver_api.dart';
import '../data/models.dart';

enum QueuedScanStatus { pending, synced, failed }

/// A card scan taken without a connection, kept on the phone until the server has answered it.
///
/// Only school-stop scans are ever queued: home pickups and drop-offs need the live guardian face check on the
/// server, so the server refuses them offline (`OFFLINE_NOT_ALLOWED`) and the app never queues them. The scan keeps
/// its original [scanId] (so a resend can never record twice) and the time the card was tapped, which the server
/// records as the checkpoint time.
class QueuedScan {
  final String scanId;
  final int tripId;
  final String cardUid;
  final int stopId;
  final String stopName;
  final DateTime recordedAt;
  final QueuedScanStatus status;
  final String? studentName;
  final String? message;

  const QueuedScan({
    required this.scanId,
    required this.tripId,
    required this.cardUid,
    required this.stopId,
    required this.stopName,
    required this.recordedAt,
    this.status = QueuedScanStatus.pending,
    this.studentName,
    this.message,
  });

  QueuedScan copyWith({QueuedScanStatus? status, String? studentName, String? message}) => QueuedScan(
        scanId: scanId,
        tripId: tripId,
        cardUid: cardUid,
        stopId: stopId,
        stopName: stopName,
        recordedAt: recordedAt,
        status: status ?? this.status,
        studentName: studentName ?? this.studentName,
        message: message ?? this.message,
      );

  Map<String, dynamic> toJson() => {
        'scanId': scanId,
        'tripId': tripId,
        'cardUid': cardUid,
        'stopId': stopId,
        'stopName': stopName,
        'recordedAt': recordedAt.toUtc().toIso8601String(),
        'status': status.name,
        'studentName': studentName,
        'message': message,
      };

  factory QueuedScan.fromJson(Map<String, dynamic> j) => QueuedScan(
        scanId: j['scanId'] as String,
        tripId: j['tripId'] as int,
        cardUid: j['cardUid'] as String,
        stopId: j['stopId'] as int,
        stopName: j['stopName'] as String? ?? '',
        recordedAt: DateTime.parse(j['recordedAt'] as String).toUtc(),
        status: QueuedScanStatus.values.firstWhere((s) => s.name == j['status'], orElse: () => QueuedScanStatus.pending),
        studentName: j['studentName'] as String?,
        message: j['message'] as String?,
      );

  /// Last four characters only, the way the app shows card numbers elsewhere.
  String get maskedUid => cardUid.length <= 4 ? cardUid : '•••• ${cardUid.substring(cardUid.length - 4)}';
}

/// Where queued scans live between launches.
abstract class ScanQueueStore {
  Future<List<QueuedScan>> load();
  Future<void> save(List<QueuedScan> scans);
}

/// Phone storage: Android Keystore / iOS Keychain backed, the same place as the sign-in session. Card numbers are
/// identifiers, so they are kept out of plain app storage.
class SecureScanQueueStore implements ScanQueueStore {
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(),
    iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock_this_device),
  );
  static const _key = 'cg_driver_offline_scans';

  @override
  Future<List<QueuedScan>> load() async {
    final raw = await _storage.read(key: _key);
    if (raw == null || raw.isEmpty) return [];
    try {
      return (jsonDecode(raw) as List).map((e) => QueuedScan.fromJson(Map<String, dynamic>.from(e as Map))).toList();
    } catch (_) {
      return [];
    }
  }

  @override
  Future<void> save(List<QueuedScan> scans) => _storage.write(key: _key, value: jsonEncode([for (final s in scans) s.toJson()]));
}

class MemoryScanQueueStore implements ScanQueueStore {
  List<QueuedScan> saved = [];
  @override
  Future<List<QueuedScan>> load() async => List.of(saved);
  @override
  Future<void> save(List<QueuedScan> scans) async => saved = List.of(scans);
}

/// The phone-side offline queue: Pending sync, Synced, Failed.
///
/// It sends pending scans oldest first, every [retryEvery] while any are waiting, and on [syncNow]. A scan stays
/// pending while the server cannot be reached; any answer from the server settles it: Synced when the server
/// recorded the checkpoint, Failed (with the server's reason) when it refused. Synced scans are kept until the next
/// day so the driver can see them; failed ones stay until dismissed.
class ScanQueue extends ChangeNotifier {
  ScanQueue({required this.api, required this.store, this.retryEvery = const Duration(seconds: 30), DateTime Function()? now})
      : _now = now ?? DateTime.now;

  final DriverApi api;
  final ScanQueueStore store;
  final Duration retryEvery;
  final DateTime Function() _now;

  List<QueuedScan> _scans = [];
  bool _syncing = false;
  Timer? _timer;
  bool _disposed = false;

  List<QueuedScan> get scans => List.unmodifiable(_scans);
  List<QueuedScan> get pending => _scans.where((s) => s.status == QueuedScanStatus.pending).toList();
  List<QueuedScan> get failed => _scans.where((s) => s.status == QueuedScanStatus.failed).toList();
  List<QueuedScan> get synced => _scans.where((s) => s.status == QueuedScanStatus.synced).toList();
  bool get syncing => _syncing;
  bool get isEmpty => _scans.isEmpty;

  int pendingForTrip(int tripId) => _scans.where((s) => s.tripId == tripId && s.status == QueuedScanStatus.pending).length;

  Future<void> load() async {
    final today = _now().toLocal();
    _scans = (await store.load())
        .where((s) =>
            s.status != QueuedScanStatus.synced ||
            (s.recordedAt.toLocal().year == today.year && s.recordedAt.toLocal().month == today.month && s.recordedAt.toLocal().day == today.day))
        .toList();
    _changed();
    _schedule();
  }

  Future<void> add(QueuedScan scan) async {
    if (_scans.any((s) => s.scanId == scan.scanId)) return;
    _scans = [..._scans, scan];
    await store.save(_scans);
    _changed();
    _schedule();
  }

  /// Sends every pending scan now. Stops at the first one the server cannot be reached for.
  Future<void> syncNow() async {
    if (_syncing) return;
    _syncing = true;
    _changed();
    try {
      for (final s in pending) {
        final settled = await _send(s);
        if (settled == null) break; // still offline
        _scans = [for (final x in _scans) x.scanId == s.scanId ? settled : x];
        await store.save(_scans);
        _changed();
      }
    } finally {
      _syncing = false;
      _changed();
      _schedule();
    }
  }

  Future<QueuedScan?> _send(QueuedScan s) async {
    try {
      final h = await api.scan(s.tripId, cardUid: s.cardUid, stopId: s.stopId, scanId: s.scanId, recordedAt: s.recordedAt, offline: true);
      return switch (h.state) {
        HandoverState.authorized => s.copyWith(status: QueuedScanStatus.synced, studentName: h.studentName, message: checkpointLabel(h.eventType)),
        HandoverState.awaitingFace =>
          s.copyWith(status: QueuedScanStatus.failed, studentName: h.studentName, message: 'This stop needs a live guardian check. Scan again while connected.'),
        HandoverState.rejected || HandoverState.expired =>
          s.copyWith(status: QueuedScanStatus.failed, studentName: h.studentName, message: h.message ?? 'Refused by the school server.'),
      };
    } on ApiException catch (e) {
      if (e.isOffline || e.statusCode >= 500 || e.statusCode == 401) return null; // try again later
      return s.copyWith(status: QueuedScanStatus.failed, message: e.message);
    }
  }

  /// Removes a failed scan the driver has dealt with.
  Future<void> dismiss(String scanId) async {
    _scans = _scans.where((s) => !(s.scanId == scanId && s.status == QueuedScanStatus.failed)).toList();
    await store.save(_scans);
    _changed();
  }

  void _schedule() {
    _timer?.cancel();
    _timer = null;
    if (_disposed || pending.isEmpty) return;
    _timer = Timer(retryEvery, syncNow);
  }

  void _changed() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _timer?.cancel();
    super.dispose();
  }
}
