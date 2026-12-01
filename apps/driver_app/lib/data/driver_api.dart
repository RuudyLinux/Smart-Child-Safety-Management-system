import 'dart:math';

import '../core/api_client.dart';
import '../location/location_source.dart';
import 'emergency.dart';
import 'models.dart';

/// The driver endpoints of ChildGuard.Api. Abstract so screens and controllers can be tested without a server.
abstract class DriverApi {
  Future<DriverAuthResult> activate(String employeeCode, String activationCode, String newPassword, String? deviceLabel);
  Future<DriverAuthResult> login(String employeeCode, String password, String deviceSecret);
  Future<DriverHome> me();

  /// The driver's own record (read-only). Older servers answer 404.
  Future<DriverProfile> profile();

  /// Refused with the server's message when the current password is wrong.
  Future<void> changePassword(String current, String next);
  Future<Trip> startTrip(TripDirection direction, {int? busId});
  Future<Trip> pauseTrip(int tripId);
  Future<Trip> resumeTrip(int tripId);
  Future<Trip> endTrip(int tripId);
  Future<List<Handover>> handovers(int tripId);
  /// [recordedAt] is when the card was tapped; [offline] marks a scan sent later from the phone's offline queue.
  Future<Handover> scan(int tripId,
      {required String cardUid, required int stopId, required String scanId, DateTime? recordedAt, bool offline = false});
  Future<LiveChallenge> challenge(int handoverId);
  Future<FaceAttempt> liveVerify(int handoverId, String challengeToken, List<LiveFrame> frames);

  /// Sends GPS fixes (1-100). Returns normally once the server has judged every fix.
  Future<void> uploadLocations(int tripId, List<GpsFix> fixes);

  /// Emergency / SOS. The body carries the phone's report id, so a resend returns the original report.
  Future<EmergencyReport> reportEmergency(Map<String, dynamic> body);
  Future<EmergencyReport> getEmergency(int emergencyId);
}

class HttpDriverApi implements DriverApi {
  final ApiClient client;
  HttpDriverApi(this.client);

  Map<String, dynamic> _map(dynamic v) => (v as Map).cast<String, dynamic>();

  @override
  Future<DriverAuthResult> activate(String employeeCode, String activationCode, String newPassword, String? deviceLabel) async =>
      DriverAuthResult.fromJson(_map(await client.post('/api/driver/auth/activate', {
        'employeeCode': employeeCode,
        'activationCode': activationCode,
        'newPassword': newPassword,
        'deviceLabel': deviceLabel,
      })));

  @override
  Future<DriverAuthResult> login(String employeeCode, String password, String deviceSecret) async =>
      DriverAuthResult.fromJson(_map(await client.post('/api/driver/auth/login', {
        'employeeCode': employeeCode,
        'password': password,
        'deviceSecret': deviceSecret,
      })));

  @override
  Future<DriverHome> me() async => DriverHome.fromJson(_map(await client.get('/api/driver/me')));

  @override
  Future<DriverProfile> profile() async => DriverProfile.fromJson(_map(await client.get('/api/driver/profile')));

  @override
  Future<void> changePassword(String current, String next) async {
    await client.post('/api/driver/auth/change-password', {'currentPassword': current, 'newPassword': next});
  }

  @override
  Future<Trip> startTrip(TripDirection direction, {int? busId}) async => Trip.fromJson(_map(await client.post('/api/driver/trips', {
        'direction': direction == TripDirection.toSchool ? 'ToSchool' : 'FromSchool',
        'busId': ?busId,
      })));

  @override
  Future<Trip> pauseTrip(int tripId) async => Trip.fromJson(_map(await client.post('/api/driver/trips/$tripId/pause')));

  @override
  Future<Trip> resumeTrip(int tripId) async => Trip.fromJson(_map(await client.post('/api/driver/trips/$tripId/resume')));

  @override
  Future<Trip> endTrip(int tripId) async => Trip.fromJson(_map(await client.post('/api/driver/trips/$tripId/end')));

  @override
  Future<List<Handover>> handovers(int tripId) async =>
      ((await client.get('/api/driver/trips/$tripId/handovers')) as List).map((e) => Handover.fromJson(_map(e))).toList();

  @override
  Future<Handover> scan(int tripId,
          {required String cardUid, required int stopId, required String scanId, DateTime? recordedAt, bool offline = false}) async =>
      Handover.fromJson(_map(await client.post('/api/driver/trips/$tripId/scans', {
        'cardUid': cardUid,
        'stopId': stopId,
        'scanId': scanId,
        'clientRecordedAt': (recordedAt ?? DateTime.now()).toUtc().toIso8601String(),
        'offline': offline,
      })));

  @override
  Future<LiveChallenge> challenge(int handoverId) async =>
      LiveChallenge.fromJson(_map(await client.post('/api/driver/handovers/$handoverId/challenge')));

  @override
  Future<void> uploadLocations(int tripId, List<GpsFix> fixes) async {
    await client.post('/api/driver/trips/$tripId/locations', {'points': fixes.map((f) => f.toJson()).toList()});
  }

  @override
  Future<EmergencyReport> reportEmergency(Map<String, dynamic> body) async =>
      EmergencyReport.fromJson(_map(await client.post('/api/driver/emergencies', body)));

  @override
  Future<EmergencyReport> getEmergency(int emergencyId) async =>
      EmergencyReport.fromJson(_map(await client.get('/api/driver/emergencies/$emergencyId')));

  @override
  Future<FaceAttempt> liveVerify(int handoverId, String challengeToken, List<LiveFrame> frames) async =>
      FaceAttempt.fromJson(_map(await client.post('/api/driver/handovers/$handoverId/live-verify', {
        'challengeToken': challengeToken,
        'frames': frames.map((f) => f.toJson()).toList(),
      }, true)));
}

/// Idempotency key for one physical tap: a resend of the same tap carries the same id.
String newScanId([Random? random]) {
  final r = random ?? Random.secure();
  return List.generate(16, (_) => r.nextInt(256).toRadixString(16).padLeft(2, '0')).join();
}
