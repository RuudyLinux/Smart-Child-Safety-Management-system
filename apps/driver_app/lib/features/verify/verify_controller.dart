import 'package:flutter/foundation.dart';

import '../../core/api_client.dart';
import '../../data/driver_api.dart';
import '../../data/models.dart';
import '../../offline/scan_queue.dart';

/// The stages of one student handover:  STUDENT RFID -> GUARDIAN FACE -> AUTOMATIC AUTHORIZATION.
enum VerifyStage {
  /// Waiting for a card.
  ready,

  /// The card UID is with the server.
  checkingCard,

  /// The server accepted the card at a home stop; an authorised guardian's live face is still required.
  awaitingFace,

  /// A challenge is open and the camera is recording the head-turn burst.
  capturingFace,

  /// The burst is with the server.
  checkingFace,

  /// The server recorded the checkpoint. The ONLY success state.
  authorized,

  /// The server refused (card, stop, journey state, face attempts used up, timed out).
  rejected,

  /// The request did not complete (no connection, server error). Nothing is known to be recorded; retry.
  error,

  /// No connection at a school stop: the scan is saved on the phone and sent when the connection returns.
  /// Not a success: nothing is recorded until the server answers.
  queued,
}

/// Drives the verification screen. It never decides anything itself: every transition comes from the server's
/// answer, and success is shown only when the server returns the handover as Authorized.
class VerifyController extends ChangeNotifier {
  VerifyController(this.api, {required this.tripId, this.queue});

  final DriverApi api;
  final int tripId;

  /// The phone's offline queue. Null where there is none (then a lost connection is an error, as before).
  final ScanQueue? queue;

  VerifyStage stage = VerifyStage.ready;
  Handover? handover;
  LiveChallenge? challenge;
  FaceResult? lastFace;
  String? error;

  ({String uid, int stopId, String scanId, DateTime tappedAt, bool school, String stopName})? _lastScan;
  VerifyStage? _failedDuring;

  bool get showSuccess => stage == VerifyStage.authorized && handover?.isAuthorized == true;
  bool get busy => stage == VerifyStage.checkingCard || stage == VerifyStage.checkingFace;

  /// Step 1. A new physical tap gets a new scan id; [retry] resends the same one so the server can recognise it.
  /// At a school stop ([schoolStop]) a scan that cannot reach the server goes to the offline queue.
  Future<void> submitCard(String uid, int stopId, {bool schoolStop = false, String stopName = ''}) => _scan(
      (uid: uid, stopId: stopId, scanId: newScanId(), tappedAt: DateTime.now().toUtc(), school: schoolStop, stopName: stopName));

  /// Step 2a: ask the server for a fresh single-use head-turn challenge.
  Future<void> beginFace() async {
    final h = handover;
    if (h == null || h.state != HandoverState.awaitingFace) return;
    _set(VerifyStage.checkingFace);
    try {
      challenge = await api.challenge(h.handoverId);
      _set(VerifyStage.capturingFace);
    } on ApiException catch (e) {
      _fail(VerifyStage.awaitingFace, e);
    }
  }

  /// Step 2b + 3: send the burst. Success only if the server answers with an Authorized handover.
  Future<void> submitFace(List<LiveFrame> frames) async {
    final h = handover;
    final ch = challenge;
    if (h == null || ch == null) return;
    challenge = null; // single use, whatever happens next
    _set(VerifyStage.checkingFace);
    try {
      final attempt = await api.liveVerify(h.handoverId, ch.token, frames);
      lastFace = attempt.face;
      _applyHandover(attempt.handover);
    } on ApiException catch (e) {
      _fail(VerifyStage.capturingFace, e);
    }
  }

  /// Leaves the camera without submitting; the next attempt asks for a new challenge.
  void cancelFace() {
    challenge = null;
    if (stage == VerifyStage.capturingFace) _set(VerifyStage.awaitingFace);
  }

  Future<void> retry() async {
    switch (_failedDuring) {
      case VerifyStage.checkingCard:
        final s = _lastScan;
        if (s != null) await _scan(s);
      case VerifyStage.capturingFace:
      case VerifyStage.awaitingFace:
        stage = VerifyStage.awaitingFace;
        await beginFace();
      default:
        reset();
    }
  }

  void reset() {
    stage = VerifyStage.ready;
    handover = null;
    challenge = null;
    lastFace = null;
    error = null;
    _lastScan = null;
    _failedDuring = null;
    notifyListeners();
  }

  Future<void> _scan(({String uid, int stopId, String scanId, DateTime tappedAt, bool school, String stopName}) s) async {
    _lastScan = s;
    handover = null;
    lastFace = null;
    _set(VerifyStage.checkingCard);
    try {
      _applyHandover(await api.scan(tripId, cardUid: s.uid, stopId: s.stopId, scanId: s.scanId, recordedAt: s.tappedAt));
    } on ApiException catch (e) {
      final q = queue;
      if (e.isOffline && s.school && q != null) {
        await q.add(QueuedScan(
            scanId: s.scanId, tripId: tripId, cardUid: s.uid, stopId: s.stopId, stopName: s.stopName, recordedAt: s.tappedAt));
        error = null;
        _failedDuring = null;
        _set(VerifyStage.queued);
        return;
      }
      if (e.isOffline && !s.school) {
        _fail(VerifyStage.checkingCard,
            ApiException('${e.message} A home stop needs the live guardian check, so it cannot be saved for later.', e.statusCode));
        return;
      }
      _fail(VerifyStage.checkingCard, e);
    }
  }

  void _applyHandover(Handover h) {
    handover = h;
    error = null;
    _failedDuring = null;
    _set(switch (h.state) {
      HandoverState.authorized => VerifyStage.authorized,
      HandoverState.awaitingFace => VerifyStage.awaitingFace,
      HandoverState.rejected || HandoverState.expired => VerifyStage.rejected,
    });
  }

  void _fail(VerifyStage during, ApiException e) {
    error = e.message;
    _failedDuring = during;
    _set(VerifyStage.error);
  }

  void _set(VerifyStage s) {
    stage = s;
    notifyListeners();
  }
}
