import 'package:flutter/foundation.dart';

import '../core/api_client.dart';
import '../core/session_store.dart';
import '../data/driver_api.dart';
import '../data/models.dart';
import '../location/location_tracker.dart';

enum AuthStatus { loading, needsActivation, needsSignIn, signedIn }

/// Sign-in state and the driver's bus and trip. The server is the only source of truth: after every trip action the
/// home data is reloaded from it.
class AppState extends ChangeNotifier {
  AppState({required this.client, required this.api, required this.store, this.tracker, DateTime Function()? now})
      : _now = now ?? DateTime.now {
    client.onUnauthorized = _onUnauthorized;
  }

  /// Bus GPS for the open trip. Null in tests that do not exercise location.
  final LocationTracker? tracker;

  final ApiClient client;
  final DriverApi api;
  final SessionStore store;
  final DateTime Function() _now;

  AuthStatus status = AuthStatus.loading;
  String? employeeCode;
  String? driverName;
  String? notice;
  DriverHome? home;
  String? homeError;
  bool working = false;

  DriverBus? get bus {
    final h = home;
    if (h == null || h.buses.isEmpty) return null;
    final open = h.openTrip;
    if (open != null) {
      for (final b in h.buses) {
        if (b.busId == open.busId) return b;
      }
    }
    return h.buses.first;
  }

  Trip? get trip => home?.openTrip;

  Future<void> init() async {
    final s = await store.read();
    employeeCode = s.employeeCode;
    driverName = s.driverName;
    if (!s.isActivated) {
      _setStatus(AuthStatus.needsActivation);
    } else if (s.tokenValidAt(_now())) {
      client.token = s.token;
      _setStatus(AuthStatus.signedIn);
      await loadHome();
    } else {
      _setStatus(AuthStatus.needsSignIn);
    }
  }

  Future<void> activate(String code, String activationCode, String password, String? deviceLabel) async {
    final r = await api.activate(code.trim(), activationCode.trim(), password, deviceLabel);
    await store.saveActivation(employeeCode: code.trim(), deviceSecret: r.deviceSecret!);
    await _signedIn(code.trim(), r);
  }

  Future<void> signIn(String password) async {
    final s = await store.read();
    if (!s.isActivated) {
      _setStatus(AuthStatus.needsActivation);
      return;
    }
    final r = await api.login(s.employeeCode!, password, s.deviceSecret!);
    await _signedIn(s.employeeCode!, r);
  }

  Future<void> _signedIn(String code, DriverAuthResult r) async {
    client.token = r.token;
    employeeCode = code;
    driverName = r.fullName;
    notice = null;
    await store.saveToken(r.token, r.expiresAt, r.fullName);
    _setStatus(AuthStatus.signedIn);
    await loadHome();
  }

  Future<void> signOut() async {
    await tracker?.stop();
    client.token = null;
    home = null;
    await store.clearToken();
    _setStatus(AuthStatus.needsSignIn);
  }

  /// Forgets this phone's activation. The school office must issue a new activation code.
  Future<void> forgetPhone() async {
    client.token = null;
    home = null;
    await store.clearAll();
    _setStatus(AuthStatus.needsActivation);
  }

  void _onUnauthorized() {
    client.token = null;
    home = null;
    notice = 'You were signed out. If this keeps happening, ask the school office whether this phone is still activated.';
    store.clearToken();
    _setStatus(AuthStatus.needsSignIn);
  }

  Future<void> loadHome() async {
    try {
      home = await api.me();
      homeError = null;
      await _syncTracking();
    } on ApiException catch (e) {
      homeError = e.message;
    }
    notifyListeners();
  }

  /// GPS runs exactly while the server says a trip is open (Active or Paused), also after the app restarts.
  Future<void> _syncTracking() async {
    final t = tracker;
    if (t == null) return;
    final open = trip;
    if (open != null && open.isOpen) {
      await t.start(open.tripId);
    } else if (t.running) {
      await t.stop();
    }
  }

  /// Asks for location again (after the driver changed the permission or switched location on).
  Future<void> retryLocation() async {
    final open = trip;
    if (tracker != null && open != null) await tracker!.start(open.tripId);
  }

  Future<String?> startTrip(TripDirection direction) => _tripAction(() => api.startTrip(direction, busId: bus?.busId));
  Future<String?> pauseTrip() => _tripAction(() => api.pauseTrip(trip!.tripId));
  Future<String?> resumeTrip() => _tripAction(() => api.resumeTrip(trip!.tripId));

  /// Returns the ended trip so the screen can show any on-board discrepancies, or an error message.
  Future<(Trip?, String?)> endTrip() async {
    working = true;
    notifyListeners();
    try {
      // Send every waiting fix while the trip still accepts them.
      await tracker?.flush();
      final ended = await api.endTrip(trip!.tripId);
      await loadHome();
      return (ended, null);
    } on ApiException catch (e) {
      return (null, e.message);
    } finally {
      working = false;
      notifyListeners();
    }
  }

  Future<String?> _tripAction(Future<Trip> Function() call) async {
    working = true;
    notifyListeners();
    try {
      await call();
      await loadHome();
      return null;
    } on ApiException catch (e) {
      await loadHome();
      return e.message;
    } finally {
      working = false;
      notifyListeners();
    }
  }

  void _setStatus(AuthStatus s) {
    status = s;
    notifyListeners();
  }
}
