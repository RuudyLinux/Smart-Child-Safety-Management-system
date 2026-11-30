import 'package:driver_app/data/driver_api.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/verify/face_burst_capture.dart';
import 'package:driver_app/rfid/mock_rfid_reader.dart';
import 'package:driver_app/rfid/rfid_reader.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('Handover parsing', () {
    test('reads the server shape', () {
      final h = Handover.fromJson({
        'handoverId': 5, 'tripId': 2, 'state': 'AwaitingFace', 'eventType': 'BusBoarding', 'requiresGuardianFace': true,
        'studentName': 'Asha', 'maskedCardUid': '****AA11', 'faceAttemptsLeft': 5,
        'expectedGuardians': [{'guardianId': 1, 'fullName': 'Priya', 'relationship': 'Mother'}],
        'receivedAt': '2026-11-06T04:30:00Z',
      });
      expect(h.state, HandoverState.awaitingFace);
      expect(h.expectedGuardians.single.fullName, 'Priya');
      expect(h.isAuthorized, isFalse);
    });

    test('an unknown state is treated as refused, never as success', () {
      expect(Handover.fromJson({'handoverId': 1, 'tripId': 1, 'state': 'SomethingNew'}).state, HandoverState.rejected);
    });

    test('DriverHome with open trip and school stop', () {
      final home = DriverHome.fromJson({
        'driverId': 7, 'fullName': 'Ravi', 'buses': [
          {'busId': 5, 'busNumber': 'B-05', 'capacity': 40, 'stops': [
            {'stopId': 33, 'sequence': 2, 'name': 'Gate', 'kind': 'School'},
            {'stopId': 31, 'sequence': 1, 'name': 'Oak', 'kind': 'Regular'},
          ], 'roster': []}
        ],
        'openTrip': {'tripId': 9, 'busId': 5, 'busNumber': 'B-05', 'routeId': 3, 'direction': 'FromSchool', 'state': 'Paused', 'discrepancies': []},
      });
      expect(home.buses.single.stops.first.name, 'Oak'); // ordered by sequence
      expect(home.buses.single.stops.last.isSchool, isTrue);
      expect(home.openTrip!.state, TripState.paused);
      expect(home.openTrip!.direction, TripDirection.fromSchool);
    });
  });

  group('Live burst', () {
    test('prompts follow the challenge steps', () {
      final plan = planPrompts(['turn_left', 'turn_right']);
      expect(plan.first.text, contains('straight'));
      expect(plan[1].text, contains('LEFT'));
      expect(plan[3].text, contains('RIGHT'));
      expect(plan.fold<int>(0, (s, p) => s + p.ms), greaterThan(2000));
    });

    test('frame count stays inside the server limits', () {
      expect(targetFrames(LiveChallenge('t', const [], DateTime.now(), 6, 16, 2)), 10);
      expect(targetFrames(LiveChallenge('t', const [], DateTime.now(), 12, 16, 2)), 12);
      expect(targetFrames(LiveChallenge('t', const [], DateTime.now(), 6, 8, 2)), 8);
    });

    test('fitToBudget drops middle frames to fit, keeps first and last', () {
      final frames = List.generate(10, (i) => LiveFrame('x' * 500000, i * 400));
      final fitted = fitToBudget(frames, 6)!;
      expect(fitted.length, 7);
      expect(fitted.first.tMs, 0);
      expect(fitted.last.tMs, 3600);
    });

    test('fitToBudget refuses an oversized frame or a burst that cannot fit', () {
      expect(fitToBudget([LiveFrame('x' * 800000, 0)], 1), isNull);
      expect(fitToBudget(List.generate(10, (i) => LiveFrame('x' * 690000, i)), 8), isNull);
    });
  });

  group('RFID', () {
    test('UIDs are normalised like the server stores them', () {
      expect(normaliseUid([0x04, 0xa2, 0x0b]), '04A20B');
    });

    test('development reader is labelled and delivers typed UIDs', () async {
      final mock = MockRfidReader();
      expect(mock.kind, RfidReaderKind.developmentMock);
      final pending = mock.readOnce();
      mock.present('04:a2-0b');
      final tag = await pending;
      expect(tag!.uid, '04A20B');
      expect(tag.isDevelopmentScan, isTrue);
    });

    test('web offers the USB reader (and no phone NFC); phones offer USB first, then NFC', () {
      final usb = MockRfidReader();
      final nfc = MockRfidReader();
      expect(RfidReaderFactory.forPlatform(usb: usb, nfc: nfc, web: true).readers.take(1), [usb]);
      expect(RfidReaderFactory.forPlatform(usb: usb, nfc: nfc, web: true).readers, isNot(contains(nfc)));
      expect(RfidReaderFactory.forPlatform(usb: usb, nfc: nfc, web: false).readers.take(2), [usb, nfc]);
    });

    test('scan ids are unique per tap', () {
      expect(newScanId(), isNot(newScanId()));
      expect(newScanId().length, 32);
    });
  });
}
