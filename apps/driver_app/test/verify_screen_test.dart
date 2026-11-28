import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/verify/verify_screen.dart';
import 'package:driver_app/rfid/mock_rfid_reader.dart';
import 'package:driver_app/rfid/rfid_reader.dart';
import 'package:driver_app/rfid/usb_wedge_rfid_reader.dart';
import 'package:driver_app/state/app_state.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'fake_api.dart';

class _MemoryStore implements SessionStore {
  @override
  Future<StoredSession> read() async => const StoredSession();
  @override
  Future<void> saveActivation({required String employeeCode, required String deviceSecret}) async {}
  @override
  Future<void> saveToken(String token, DateTime expiresAt, String driverName) async {}
  @override
  Future<void> clearToken() async {}
  @override
  Future<void> clearAll() async {}
}

void main() {
  final bus = DriverBus(5, 'B-05', null, 40, 3, 'North', [
    TripStop(31, 1, 'Oak Street', null, StopKind.regular, null, null),
    TripStop(33, 2, 'School gate', null, StopKind.school, null, null),
  ], const []);
  final trip = Trip(1, 5, 'B-05', 3, 'North', TripDirection.toSchool, TripState.active, DateTime.now(), null, 0, const []);

  Future<FakeDriverApi> pump(WidgetTester tester, {RfidReader? reader}) async {
    final api = FakeDriverApi();
    final app = AppState(client: ApiClient(baseUrl: 'http://test'), api: api, store: _MemoryStore());
    await tester.pumpWidget(MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: app),
        Provider.value(value: RfidReaderFactory([reader ?? MockRfidReader()])),
      ],
      child: MaterialApp(home: VerifyScreen(trip: trip, bus: bus)),
    ));
    await tester.pumpAndSettle();
    return api;
  }

  testWidgets('shows the three stages and labels the development reader', (tester) async {
    await pump(tester);
    expect(find.text('Student RFID'), findsOneWidget);
    expect(find.text('Guardian face'), findsOneWidget);
    expect(find.text('Authorization'), findsOneWidget);
    expect(find.textContaining('DEVELOPMENT READER'), findsOneWidget);
  });

  testWidgets('home stop: accepted card asks for the guardian face and shows no success', (tester) async {
    final api = await pump(tester);
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    await tester.enterText(find.byType(TextField), 'AA11');
    await tester.tap(find.text('Use this UID'));
    await tester.pumpAndSettle();
    expect(find.text('Scan guardian face'), findsOneWidget);
    expect(find.textContaining('recorded'), findsNothing);
    expect(api.scans.single.stopId, 31);
  });

  testWidgets('refused card shows the reason from the server', (tester) async {
    final api = await pump(tester);
    api.scanAnswers.add(handover(HandoverState.rejected, code: 'WRONG_BUS', message: 'Asha is not assigned to this bus.'));
    await tester.enterText(find.byType(TextField), 'AA11');
    await tester.tap(find.text('Use this UID'));
    await tester.pumpAndSettle();
    expect(find.text('Not authorised'), findsOneWidget);
    expect(find.text('Asha is not assigned to this bus.'), findsOneWidget);
  });

  testWidgets('USB reader: the typed card number is sent once to the server', (tester) async {
    final api = await pump(tester, reader: UsbWedgeRfidReader());
    api.scanAnswers.add(handover(HandoverState.awaitingFace, event: 'BusBoarding', face: true));
    await tester.tap(find.text('Scan student card'));
    await tester.pump();
    expect(find.text('Waiting for the card…'), findsOneWidget);
    for (final c in '0004521987'.split('')) {
      await tester.sendKeyDownEvent(LogicalKeyboardKey.digit1, character: c);
      await tester.sendKeyUpEvent(LogicalKeyboardKey.digit1);
    }
    await tester.sendKeyEvent(LogicalKeyboardKey.enter);
    await tester.pumpAndSettle();
    expect(api.scans.single.cardUid, '0004521987');
    expect(find.text('Scan guardian face'), findsOneWidget);
  });
}
