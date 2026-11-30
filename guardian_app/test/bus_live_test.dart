import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:guardian_app/models/bus_live.dart';
import 'package:guardian_app/screens/transport/bus_live_screen.dart';

Map<String, dynamic> _json({String? gpsStatus = 'Live', Map<String, dynamic>? eta, String state = 'Active', String? etaNote}) => {
      'studentId': 101,
      'studentName': 'Asha',
      'hasBus': true,
      'busNumber': 'B-05',
      'registrationNumber': 'GJ05AB1234',
      'routeName': 'North',
      'driverName': 'Ravi Kumar',
      'stops': [
        {'stopId': 33, 'sequence': 2, 'name': 'School gate', 'kind': 'School', 'latitude': 21.25, 'longitude': 72.9, 'isPickup': false, 'isDrop': false},
        {'stopId': 31, 'sequence': 1, 'name': 'Oak Street', 'kind': 'Regular', 'latitude': 21.17, 'longitude': 72.83, 'isPickup': true, 'isDrop': true},
      ],
      'trip': {'tripId': 9, 'direction': 'ToSchool', 'state': state, 'startedAt': '2026-11-06T01:40:00Z'},
      if (gpsStatus != null)
        'gps': {'status': gpsStatus, 'latitude': 21.18, 'longitude': 72.83, 'accuracyMeters': 8, 'speedKmh': 30, 'recordedAt': '2026-11-06T01:50:00Z', 'ageSeconds': 12},
      if (eta != null) 'eta': eta,
      'etaNote': etaNote,
      'studentStatus': 'WaitingForBus',
    };

void main() {
  test('parses the server shape; stops ordered; own stop flagged', () {
    final l = BusLive.fromJson(_json(eta: {'minutes': 4, 'distanceKm': 2.3, 'stopId': 31, 'stopName': 'Oak Street'}));
    expect(l.stops.first.name, 'Oak Street');
    expect(l.stops.first.isPickup, isTrue);
    expect(l.stops.last.isSchool, isTrue);
    expect(l.gps!.status, LiveGpsStatus.live);
    expect(l.eta!.minutes, 4);
    expect(l.headline, contains('on its way'));
  });

  test('an unknown GPS status is never shown as live', () {
    final l = BusLive.fromJson(_json(gpsStatus: 'SomethingNew'));
    expect(l.gps!.status, LiveGpsStatus.unknown);
    expect(l.headline, isNot(contains('on its way')));
  });

  test('headlines for stale, ended and no bus', () {
    expect(BusLive.fromJson(_json(gpsStatus: 'Stale')).headline, contains('not updated'));
    expect(BusLive.fromJson(_json(gpsStatus: null, state: 'Completed')).headline, contains('ended'));
    expect(BusLive.fromJson({'studentId': 1, 'studentName': 'A', 'hasBus': false}).headline, 'No bus assigned');
  });

  test('age text', () {
    expect(ageText(5), 'just now');
    expect(ageText(45), '45 s ago');
    expect(ageText(180), '3 min ago');
  });

  testWidgets('summary shows the estimate when the server gives one', (tester) async {
    final l = BusLive.fromJson(_json(eta: {'minutes': 4, 'distanceKm': 2.3, 'stopId': 31, 'stopName': 'Oak Street'}));
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: SingleChildScrollView(child: BusLiveSummary(live: l)))));
    expect(find.textContaining('About 4 min to Oak Street'), findsOneWidget);
    expect(find.textContaining('Driver Ravi Kumar'), findsOneWidget);
  });

  testWidgets('summary shows why there is no estimate', (tester) async {
    final l = BusLive.fromJson(_json(gpsStatus: 'Stale', etaNote: 'Arrival time is not available: the bus position is not current.'));
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: SingleChildScrollView(child: BusLiveSummary(live: l)))));
    expect(find.byKey(const Key('eta')), findsNothing);
    expect(find.textContaining('not current'), findsOneWidget);
  });
}
