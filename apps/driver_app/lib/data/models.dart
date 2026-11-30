/// DTOs as the API sends them (camelCase JSON, enums as names). Parsing is lenient about extra fields so
/// additive API changes never break the app.
library;

DateTime? _date(dynamic v) => v is String ? DateTime.tryParse(v)?.toLocal() : null;
int? _int(dynamic v) => v is num ? v.toInt() : null;
double? _double(dynamic v) => v is num ? v.toDouble() : null;
List<Map<String, dynamic>> _list(dynamic v) => v is List ? v.whereType<Map<String, dynamic>>().toList() : const [];

class DriverAuthResult {
  final String token;
  final DateTime expiresAt;
  final int driverId;
  final String fullName;
  final int deviceId;
  final String? deviceSecret;

  DriverAuthResult(this.token, this.expiresAt, this.driverId, this.fullName, this.deviceId, this.deviceSecret);

  factory DriverAuthResult.fromJson(Map<String, dynamic> j) => DriverAuthResult(
        j['token'] as String,
        DateTime.parse(j['expiresAt'] as String),
        _int(j['driverId'])!,
        j['fullName'] as String? ?? '',
        _int(j['deviceId'])!,
        j['deviceSecret'] as String?,
      );
}

enum StopKind { regular, school }

class TripStop {
  final int stopId;
  final int sequence;
  final String name;
  final String? address;
  final StopKind kind;
  final String? pickupTime;
  final String? dropTime;

  TripStop(this.stopId, this.sequence, this.name, this.address, this.kind, this.pickupTime, this.dropTime);

  bool get isSchool => kind == StopKind.school;

  factory TripStop.fromJson(Map<String, dynamic> j) => TripStop(
        _int(j['stopId'])!,
        _int(j['sequence']) ?? 0,
        j['name'] as String? ?? '',
        j['address'] as String?,
        j['kind'] == 'School' ? StopKind.school : StopKind.regular,
        j['pickupTime'] as String?,
        j['dropTime'] as String?,
      );
}

class RosterStudent {
  final int studentId;
  final String fullName;
  final String? grade;
  final int? pickupStopId;
  final String? pickupStopName;
  final int? dropStopId;
  final String? dropStopName;
  final String? pickupStopIssue;
  final String? dropStopIssue;
  final String? lastEventToday;
  final bool onBus;

  RosterStudent(this.studentId, this.fullName, this.grade, this.pickupStopId, this.pickupStopName, this.dropStopId,
      this.dropStopName, this.pickupStopIssue, this.dropStopIssue, this.lastEventToday, this.onBus);

  factory RosterStudent.fromJson(Map<String, dynamic> j) => RosterStudent(
        _int(j['studentId'])!,
        j['fullName'] as String? ?? '',
        j['grade'] as String?,
        _int(j['pickupStopId']),
        j['pickupStopName'] as String?,
        _int(j['dropStopId']),
        j['dropStopName'] as String?,
        j['pickupStopIssue'] as String?,
        j['dropStopIssue'] as String?,
        j['lastEventToday'] as String?,
        j['onBus'] == true,
      );
}

class DriverBus {
  final int busId;
  final String busNumber;
  final String? registrationNumber;
  final int capacity;
  final int? routeId;
  final String? routeName;
  final List<TripStop> stops;
  final List<RosterStudent> roster;

  DriverBus(this.busId, this.busNumber, this.registrationNumber, this.capacity, this.routeId, this.routeName, this.stops, this.roster);

  factory DriverBus.fromJson(Map<String, dynamic> j) => DriverBus(
        _int(j['busId'])!,
        j['busNumber'] as String? ?? '',
        j['registrationNumber'] as String?,
        _int(j['capacity']) ?? 0,
        _int(j['routeId']),
        j['routeName'] as String?,
        _list(j['stops']).map(TripStop.fromJson).toList()..sort((a, b) => a.sequence.compareTo(b.sequence)),
        _list(j['roster']).map(RosterStudent.fromJson).toList(),
      );
}

enum TripDirection { toSchool, fromSchool }

enum TripState { active, paused, completed }

class TripDiscrepancy {
  final int discrepancyId;
  final int studentId;
  final String studentName;

  TripDiscrepancy(this.discrepancyId, this.studentId, this.studentName);

  factory TripDiscrepancy.fromJson(Map<String, dynamic> j) =>
      TripDiscrepancy(_int(j['discrepancyId'])!, _int(j['studentId'])!, j['studentName'] as String? ?? '');
}

class Trip {
  final int tripId;
  final int busId;
  final String busNumber;
  final int routeId;
  final String? routeName;
  final TripDirection direction;
  final TripState state;
  final DateTime? startedAt;
  final DateTime? endedAt;
  final int onboardAtEnd;
  final List<TripDiscrepancy> discrepancies;

  Trip(this.tripId, this.busId, this.busNumber, this.routeId, this.routeName, this.direction, this.state, this.startedAt,
      this.endedAt, this.onboardAtEnd, this.discrepancies);

  bool get isOpen => state != TripState.completed;

  factory Trip.fromJson(Map<String, dynamic> j) => Trip(
        _int(j['tripId'])!,
        _int(j['busId'])!,
        j['busNumber'] as String? ?? '',
        _int(j['routeId']) ?? 0,
        j['routeName'] as String?,
        j['direction'] == 'FromSchool' ? TripDirection.fromSchool : TripDirection.toSchool,
        switch (j['state']) { 'Paused' => TripState.paused, 'Completed' => TripState.completed, _ => TripState.active },
        _date(j['startedAt']),
        _date(j['endedAt']),
        _int(j['onboardAtEnd']) ?? 0,
        _list(j['discrepancies']).map(TripDiscrepancy.fromJson).toList(),
      );
}

class DriverHome {
  final int driverId;
  final String fullName;
  final String? employeeCode;
  final List<DriverBus> buses;
  final Trip? openTrip;

  DriverHome(this.driverId, this.fullName, this.employeeCode, this.buses, this.openTrip);

  factory DriverHome.fromJson(Map<String, dynamic> j) => DriverHome(
        _int(j['driverId'])!,
        j['fullName'] as String? ?? '',
        j['employeeCode'] as String?,
        _list(j['buses']).map(DriverBus.fromJson).toList(),
        j['openTrip'] is Map<String, dynamic> ? Trip.fromJson(j['openTrip'] as Map<String, dynamic>) : null,
      );
}

/// The server's decision on one scan. Only [HandoverState.authorized] means a checkpoint was recorded.
enum HandoverState { awaitingFace, authorized, rejected, expired }

class HandoverGuardian {
  final int guardianId;
  final String fullName;
  final String? relationship;

  HandoverGuardian(this.guardianId, this.fullName, this.relationship);

  factory HandoverGuardian.fromJson(Map<String, dynamic> j) =>
      HandoverGuardian(_int(j['guardianId'])!, j['fullName'] as String? ?? '', j['relationship'] as String?);
}

class Handover {
  final int handoverId;
  final int tripId;
  final HandoverState state;
  final String? eventType;
  final bool requiresGuardianFace;
  final int? studentId;
  final String? studentName;
  final String? grade;
  final String maskedCardUid;
  final int? stopId;
  final String? stopName;
  final String? rejectCode;
  final String? message;
  final int? guardianId;
  final String? guardianName;
  final String? guardianRelationship;
  final double? matchScore;
  final DateTime? receivedAt;
  final DateTime? eventTime;
  final DateTime? expiresAt;
  final int faceAttemptsLeft;
  final List<HandoverGuardian> expectedGuardians;
  final bool submittedOffline;

  Handover(
      {required this.handoverId,
      required this.tripId,
      required this.state,
      this.eventType,
      this.requiresGuardianFace = false,
      this.studentId,
      this.studentName,
      this.grade,
      this.maskedCardUid = '',
      this.stopId,
      this.stopName,
      this.rejectCode,
      this.message,
      this.guardianId,
      this.guardianName,
      this.guardianRelationship,
      this.matchScore,
      this.receivedAt,
      this.eventTime,
      this.expiresAt,
      this.faceAttemptsLeft = 0,
      this.expectedGuardians = const [],
      this.submittedOffline = false});

  bool get isAuthorized => state == HandoverState.authorized;

  factory Handover.fromJson(Map<String, dynamic> j) => Handover(
        handoverId: _int(j['handoverId'])!,
        tripId: _int(j['tripId'])!,
        state: switch (j['state']) {
          'Authorized' => HandoverState.authorized,
          'AwaitingFace' => HandoverState.awaitingFace,
          'Expired' => HandoverState.expired,
          // Anything unknown is treated as refused: the app never assumes success.
          _ => HandoverState.rejected,
        },
        eventType: j['eventType'] as String?,
        requiresGuardianFace: j['requiresGuardianFace'] == true,
        studentId: _int(j['studentId']),
        studentName: j['studentName'] as String?,
        grade: j['grade'] as String?,
        maskedCardUid: j['maskedCardUid'] as String? ?? '',
        stopId: _int(j['stopId']),
        stopName: j['stopName'] as String?,
        rejectCode: j['rejectCode'] as String?,
        message: j['message'] as String?,
        guardianId: _int(j['guardianId']),
        guardianName: j['guardianName'] as String?,
        guardianRelationship: j['guardianRelationship'] as String?,
        matchScore: _double(j['matchScore']),
        receivedAt: _date(j['receivedAt']),
        eventTime: _date(j['eventTime']),
        expiresAt: _date(j['expiresAt']),
        faceAttemptsLeft: _int(j['faceAttemptsLeft']) ?? 0,
        expectedGuardians: _list(j['expectedGuardians']).map(HandoverGuardian.fromJson).toList(),
        submittedOffline: j['submittedOffline'] == true,
      );
}

class LiveChallenge {
  final String token;
  final List<String> steps;
  final DateTime expiresAt;
  final int minFrames;
  final int maxFrames;
  final double minSeconds;

  LiveChallenge(this.token, this.steps, this.expiresAt, this.minFrames, this.maxFrames, this.minSeconds);

  factory LiveChallenge.fromJson(Map<String, dynamic> j) => LiveChallenge(
        j['challengeToken'] as String,
        (j['steps'] as List? ?? const []).map((e) => e.toString()).toList(),
        DateTime.parse(j['expiresAt'] as String),
        _int(j['minFrames']) ?? 6,
        _int(j['maxFrames']) ?? 16,
        _double(j['minSeconds']) ?? 2,
      );
}

class LiveFrame {
  final String imageBase64;
  final int tMs;
  LiveFrame(this.imageBase64, this.tMs);
  Map<String, dynamic> toJson() => {'imageBase64': imageBase64, 'tMs': tMs};
}

/// The layered face result. Only a summary is shown to the driver; the decision is the handover's state.
class FaceResult {
  final bool verified;
  final String outcome;
  final String message;
  final String? liveness;
  final String? authorisation;
  final int attemptsRemaining;

  FaceResult(this.verified, this.outcome, this.message, this.liveness, this.authorisation, this.attemptsRemaining);

  factory FaceResult.fromJson(Map<String, dynamic> j) => FaceResult(
        j['verified'] == true,
        j['outcome'] as String? ?? '',
        j['message'] as String? ?? '',
        j['liveness'] as String?,
        j['authorisation'] as String?,
        _int(j['attemptsRemaining']) ?? 0,
      );
}

class FaceAttempt {
  final Handover handover;
  final FaceResult? face;
  FaceAttempt(this.handover, this.face);

  factory FaceAttempt.fromJson(Map<String, dynamic> j) => FaceAttempt(
        Handover.fromJson(j['handover'] as Map<String, dynamic>),
        j['face'] is Map<String, dynamic> ? FaceResult.fromJson(j['face'] as Map<String, dynamic>) : null,
      );
}

String checkpointLabel(String? eventType) => switch (eventType) {
      'BusBoarding' => 'Bus boarding',
      'SchoolArrival' => 'School arrival',
      'SchoolDeparture' => 'School departure',
      'BusDropoff' => 'Bus drop-off',
      _ => 'Checkpoint',
    };

class DriverProfileBus {
  final int busId;
  final String busNumber;
  final String? registrationNumber;
  final String? routeName;

  DriverProfileBus(this.busId, this.busNumber, this.registrationNumber, this.routeName);

  factory DriverProfileBus.fromJson(Map<String, dynamic> j) => DriverProfileBus(
        _int(j['busId'])!,
        j['busNumber'] as String? ?? '',
        j['registrationNumber'] as String?,
        j['routeName'] as String?,
      );
}

/// A calendar date from the API ("2027-01-31"). Kept as a plain date: no time-zone shift.
DateTime? _dateOnly(dynamic v) {
  if (v is! String || v.length < 10) return null;
  final d = DateTime.tryParse(v.substring(0, 10));
  return d == null ? null : DateTime(d.year, d.month, d.day);
}

/// The driver's own record as the school office keeps it. Read-only in the app.
class DriverProfile {
  final int driverId;
  final String fullName;
  final String? employeeCode;
  final String? phone;
  final String? email;

  /// The postal address in one line, or null when the office has none.
  final String? address;
  final String? licenseNumber;
  final String? licenseCategory;
  final DateTime? licenseExpiresOn;
  final DateTime? joinedOn;
  final String? emergencyContactName;
  final String? emergencyContactPhone;
  final bool hasPhoto;
  final List<DriverProfileBus> buses;

  DriverProfile(
      {required this.driverId,
      required this.fullName,
      this.employeeCode,
      this.phone,
      this.email,
      this.address,
      this.licenseNumber,
      this.licenseCategory,
      this.licenseExpiresOn,
      this.joinedOn,
      this.emergencyContactName,
      this.emergencyContactPhone,
      this.hasPhoto = false,
      this.buses = const []});

  static String? _addressLine(dynamic a) {
    if (a is! Map) return null;
    final parts = ['line1', 'line2', 'locality', 'landmark', 'city', 'district', 'state', 'postalCode', 'country']
        .map((k) => (a[k] as String?)?.trim())
        .whereType<String>()
        .where((p) => p.isNotEmpty)
        .toList();
    return parts.isEmpty ? null : parts.join(', ');
  }

  factory DriverProfile.fromJson(Map<String, dynamic> j) => DriverProfile(
        driverId: _int(j['driverId'])!,
        fullName: j['fullName'] as String? ?? '',
        employeeCode: j['employeeCode'] as String?,
        phone: j['phone'] as String?,
        email: j['email'] as String?,
        address: _addressLine(j['address']),
        licenseNumber: j['licenseNumber'] as String?,
        licenseCategory: j['licenseCategory'] as String?,
        licenseExpiresOn: _dateOnly(j['licenseExpiresOn']),
        joinedOn: _dateOnly(j['joinedOn']),
        emergencyContactName: j['emergencyContactName'] as String?,
        emergencyContactPhone: j['emergencyContactPhone'] as String?,
        hasPhoto: j['hasPhoto'] == true,
        buses: _list(j['buses']).map(DriverProfileBus.fromJson).toList(),
      );
}

/// 'expired' (before today), 'soon' (today up to 30 days ahead), 'ok', or 'none' when no expiry date is known.
String licenceState(DateTime? expires, DateTime today) {
  if (expires == null) return 'none';
  final e = DateTime(expires.year, expires.month, expires.day);
  final t = DateTime(today.year, today.month, today.day);
  if (e.isBefore(t)) return 'expired';
  if (!e.isAfter(t.add(const Duration(days: 30)))) return 'soon';
  return 'ok';
}
