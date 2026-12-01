import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/data/driver_api.dart';
import 'package:driver_app/data/models.dart';

/// Scriptable stand-in for the server. Each call pops the next scripted answer (or throws it).
class FakeDriverApi implements DriverApi {
  final List<Object> scanAnswers = [];
  final List<Object> challengeAnswers = [];
  final List<Object> liveAnswers = [];
  final List<({String cardUid, int stopId, String scanId, bool offline, DateTime? recordedAt})> scans = [];
  int liveCalls = 0;

  T _next<T>(List<Object> answers) {
    final a = answers.removeAt(0);
    if (a is Exception) throw a;
    return a as T;
  }

  @override
  Future<Handover> scan(int tripId,
      {required String cardUid, required int stopId, required String scanId, DateTime? recordedAt, bool offline = false}) async {
    scans.add((cardUid: cardUid, stopId: stopId, scanId: scanId, offline: offline, recordedAt: recordedAt));
    return _next<Handover>(scanAnswers);
  }

  @override
  Future<LiveChallenge> challenge(int handoverId) async => _next<LiveChallenge>(challengeAnswers);

  @override
  Future<FaceAttempt> liveVerify(int handoverId, String challengeToken, List<LiveFrame> frames) async {
    liveCalls++;
    return _next<FaceAttempt>(liveAnswers);
  }

  /// What `me()` returns; set it before loading the dashboard.
  DriverHome? meAnswer;

  @override
  Future<DriverHome> me() async => meAnswer!;

  /// What `profile()` returns or throws.
  Object? profileAnswer;

  @override
  Future<DriverProfile> profile() async {
    final a = profileAnswer;
    if (a is Exception) throw a;
    return a as DriverProfile;
  }

  /// Null = accepted; an exception = refused.
  Exception? changePasswordAnswer;
  final List<(String, String)> passwordChanges = [];

  @override
  Future<void> changePassword(String current, String next) async {
    passwordChanges.add((current, next));
    if (changePasswordAnswer != null) throw changePasswordAnswer!;
  }

  final List<(int, int)> locationUploads = [];

  @override
  Future<void> uploadLocations(int tripId, List<dynamic> fixes) async => locationUploads.add((tripId, fixes.length));

  @override
  noSuchMethod(Invocation invocation) => throw UnimplementedError(invocation.memberName.toString());
}

Handover handover(HandoverState state, {String? event, bool face = false, String? code, String? message, int attempts = 5, int? guardianId, String? guardianName}) =>
    Handover(
      handoverId: 11,
      tripId: 1,
      state: state,
      eventType: event,
      requiresGuardianFace: face,
      studentId: 101,
      studentName: 'Asha',
      maskedCardUid: '****11',
      rejectCode: code,
      message: message,
      faceAttemptsLeft: attempts,
      guardianId: guardianId,
      guardianName: guardianName,
    );

LiveChallenge challenge() => LiveChallenge('TOKEN', ['turn_left', 'turn_right'], DateTime.now().add(const Duration(minutes: 1)), 6, 16, 2);

FaceResult face({required bool verified, String message = 'msg', int attempts = 4}) =>
    FaceResult(verified, verified ? 'PickupEligible' : 'NotRecognised', message, verified ? 'Pass' : 'Pass', verified ? 'Authorised' : 'NotEvaluated', attempts);

ApiException offline() => ApiException('No connection to the school server.', 0);
