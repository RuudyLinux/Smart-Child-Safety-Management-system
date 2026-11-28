import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../core/api_client.dart';
import '../../data/driver_api.dart';
import '../../data/emergency.dart';
import '../../location/location_source.dart';

enum EmergencyStage {
  editing,
  sending,

  /// Not yet received by the server (no connection or server error). Retrying with the same report id.
  retrying,

  /// The server stored the report and alerted the school.
  sent,

  /// The server refused the report (for example a missing description); the driver must correct it.
  failed,
}

/// Sends one emergency report and keeps trying until the server has it. Each report has one id for all its retries, so
/// the school receives it once however many times it is resent. "Sent" is shown only after the server confirms.
class EmergencyController extends ChangeNotifier {
  EmergencyController(this.api, {Future<GpsFix?> Function()? position, this.autoTimers = true, this.retryEvery = const Duration(seconds: 10)})
      // ignore: prefer_initializing_formals, named parameters cannot be private
      : _position = position;

  final DriverApi api;
  final Future<GpsFix?> Function()? _position;
  final bool autoTimers;
  final Duration retryEvery;

  EmergencyStage stage = EmergencyStage.editing;
  EmergencyReport? report;
  String? error;
  int attempts = 0;

  Map<String, dynamic>? _body;
  Timer? _retry;
  Timer? _poll;

  Future<void> send(EmergencyKind kind, String? description) async {
    if (stage == EmergencyStage.sending || stage == EmergencyStage.sent) return;
    _set(EmergencyStage.sending);
    GpsFix? fix;
    try {
      fix = await _position?.call().timeout(const Duration(seconds: 8));
    } catch (_) {
      fix = null; // a report without a position is better than a late one
    }
    final text = description?.trim();
    _body = {
      'clientReportId': _body?['clientReportId'] ?? newScanId(),
      'type': kind.apiName,
      if (text != null && text.isNotEmpty) 'description': text,
      if (fix != null) ...{
        'latitude': fix.latitude,
        'longitude': fix.longitude,
        'accuracy': fix.accuracy,
        'locationRecordedAt': fix.recordedAt.toUtc().toIso8601String(),
      },
      'reportedAt': DateTime.now().toUtc().toIso8601String(),
    };
    await _attempt();
  }

  Future<void> retry() async {
    if (_body == null || stage == EmergencyStage.sent) return;
    await _attempt();
  }

  Future<void> _attempt() async {
    _retry?.cancel();
    attempts++;
    try {
      report = await api.reportEmergency(_body!);
      error = null;
      _set(EmergencyStage.sent);
      if (autoTimers) _poll = Timer.periodic(const Duration(seconds: 15), (_) => refresh());
    } on ApiException catch (e) {
      error = e.message;
      if (e.isOffline || e.statusCode >= 500 || e.statusCode == 429) {
        _set(EmergencyStage.retrying);
        if (autoTimers) _retry = Timer(retryEvery, retry);
      } else {
        // A real refusal: keep the id only if the driver resends the same report unchanged.
        _body = {'clientReportId': _body!['clientReportId']};
        _set(EmergencyStage.failed);
      }
    }
  }

  /// Fetches the report's status (acknowledged / resolved by the school).
  Future<void> refresh() async {
    final r = report;
    if (r == null) return;
    try {
      report = await api.getEmergency(r.emergencyId);
      notifyListeners();
      if (report!.status == 'Resolved') _poll?.cancel();
    } on ApiException {
      // Keep showing the last known status.
    }
  }

  /// Ready for a new, separate report.
  void reset() {
    _retry?.cancel();
    _poll?.cancel();
    _body = null;
    report = null;
    error = null;
    attempts = 0;
    _set(EmergencyStage.editing);
  }

  void _set(EmergencyStage s) {
    stage = s;
    notifyListeners();
  }

  @override
  void dispose() {
    _retry?.cancel();
    _poll?.cancel();
    super.dispose();
  }
}
