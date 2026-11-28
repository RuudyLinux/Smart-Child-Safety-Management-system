// The child's bus right now (GET /api/me/students/{id}/bus-live). Every field tolerates absence, and an unknown
// status is shown as "unknown", never as live.

DateTime? _instant(dynamic v) => v == null ? null : DateTime.tryParse(v.toString())?.toLocal();
double? _d(dynamic v) => v is num ? v.toDouble() : null;
int? _i(dynamic v) => v is num ? v.toInt() : null;

class LiveStop {
  final int stopId;
  final int sequence;
  final String name;
  final bool isSchool;
  final double? latitude;
  final double? longitude;
  final bool isPickup;
  final bool isDrop;

  LiveStop(this.stopId, this.sequence, this.name, this.isSchool, this.latitude, this.longitude, this.isPickup, this.isDrop);

  bool get hasPosition => latitude != null && longitude != null;

  factory LiveStop.fromJson(Map<String, dynamic> j) => LiveStop(
        _i(j['stopId']) ?? 0,
        _i(j['sequence']) ?? 0,
        j['name']?.toString() ?? '',
        j['kind'] == 'School',
        _d(j['latitude']),
        _d(j['longitude']),
        j['isPickup'] == true,
        j['isDrop'] == true,
      );
}

class LiveTrip {
  final int tripId;
  final bool toSchool;
  final String state; // Active | Paused | Completed
  final DateTime? startedAt;
  final DateTime? endedAt;

  LiveTrip(this.tripId, this.toSchool, this.state, this.startedAt, this.endedAt);

  bool get isOpen => state == 'Active' || state == 'Paused';

  factory LiveTrip.fromJson(Map<String, dynamic> j) => LiveTrip(
        _i(j['tripId']) ?? 0,
        j['direction'] != 'FromSchool',
        j['state']?.toString() ?? '',
        _instant(j['startedAt']),
        _instant(j['endedAt']),
      );
}

enum LiveGpsStatus { live, stale, noData, ended, unknown }

class LiveGps {
  final LiveGpsStatus status;
  final double? latitude;
  final double? longitude;
  final double? accuracyMeters;
  final double? speedKmh;
  final double? heading;
  final DateTime? recordedAt;
  final double? ageSeconds;

  LiveGps(this.status, this.latitude, this.longitude, this.accuracyMeters, this.speedKmh, this.heading, this.recordedAt, this.ageSeconds);

  bool get hasPosition => latitude != null && longitude != null;

  factory LiveGps.fromJson(Map<String, dynamic> j) => LiveGps(
        switch (j['status']) {
          'Live' => LiveGpsStatus.live,
          'Stale' => LiveGpsStatus.stale,
          'NoData' => LiveGpsStatus.noData,
          'Ended' => LiveGpsStatus.ended,
          _ => LiveGpsStatus.unknown,
        },
        _d(j['latitude']),
        _d(j['longitude']),
        _d(j['accuracyMeters']),
        _d(j['speedKmh']),
        _d(j['headingDegrees']),
        _instant(j['recordedAt']),
        _d(j['ageSeconds']),
      );
}

class LiveEta {
  final int minutes;
  final double distanceKm;
  final int stopId;
  final String stopName;
  LiveEta(this.minutes, this.distanceKm, this.stopId, this.stopName);

  factory LiveEta.fromJson(Map<String, dynamic> j) =>
      LiveEta(_i(j['minutes']) ?? 0, _d(j['distanceKm']) ?? 0, _i(j['stopId']) ?? 0, j['stopName']?.toString() ?? '');
}

class BusLive {
  final int studentId;
  final String studentName;
  final bool hasBus;
  final String? busNumber;
  final String? registrationNumber;
  final String? routeName;
  final String? driverName;
  final List<LiveStop> stops;
  final LiveTrip? trip;
  final LiveGps? gps;
  final LiveEta? eta;
  final String? etaNote;
  final String studentStatus; // NoTripToday | WaitingForBus | OnBus | AtSchool | DroppedOff
  final DateTime? lastEventAt;

  BusLive({
    required this.studentId,
    required this.studentName,
    required this.hasBus,
    this.busNumber,
    this.registrationNumber,
    this.routeName,
    this.driverName,
    this.stops = const [],
    this.trip,
    this.gps,
    this.eta,
    this.etaNote,
    this.studentStatus = 'NoTripToday',
    this.lastEventAt,
  });

  factory BusLive.fromJson(Map<String, dynamic> j) => BusLive(
        studentId: _i(j['studentId']) ?? 0,
        studentName: j['studentName']?.toString() ?? '',
        hasBus: j['hasBus'] == true,
        busNumber: j['busNumber']?.toString(),
        registrationNumber: j['registrationNumber']?.toString(),
        routeName: j['routeName']?.toString(),
        driverName: j['driverName']?.toString(),
        stops: (j['stops'] as List? ?? []).map((e) => LiveStop.fromJson((e as Map).cast<String, dynamic>())).toList()
          ..sort((a, b) => a.sequence.compareTo(b.sequence)),
        trip: j['trip'] is Map ? LiveTrip.fromJson((j['trip'] as Map).cast<String, dynamic>()) : null,
        gps: j['gps'] is Map ? LiveGps.fromJson((j['gps'] as Map).cast<String, dynamic>()) : null,
        eta: j['eta'] is Map ? LiveEta.fromJson((j['eta'] as Map).cast<String, dynamic>()) : null,
        etaNote: j['etaNote']?.toString(),
        studentStatus: j['studentStatus']?.toString() ?? 'NoTripToday',
        lastEventAt: _instant(j['lastEventAt']),
      );

  /// Headline for the guardian, from server data only.
  String get headline {
    if (!hasBus) return 'No bus assigned';
    final t = trip;
    if (t == null) return 'No bus trip running right now';
    if (!t.isOpen) return 'Today\'s ${t.toSchool ? 'morning' : 'afternoon'} trip has ended';
    if (t.state == 'Paused') return 'Bus $busNumber has paused its trip';
    return switch (gps?.status) {
      LiveGpsStatus.live => 'Bus $busNumber is on its way',
      LiveGpsStatus.stale => 'Bus $busNumber: position not updated recently',
      _ => 'Bus $busNumber started its trip; waiting for its position',
    };
  }

  String get studentStatusLabel => switch (studentStatus) {
        'WaitingForBus' => 'Waiting for the bus',
        'OnBus' => 'On the bus',
        'AtSchool' => 'At school',
        'DroppedOff' => 'Dropped off',
        _ => 'No bus trip yet today',
      };
}

/// "just now", "45 s ago", "3 min ago".
String ageText(double? seconds) {
  if (seconds == null) return '';
  if (seconds < 10) return 'just now';
  if (seconds < 90) return '${seconds.round()} s ago';
  return '${(seconds / 60).round()} min ago';
}
