import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/core/theme.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/home/home_screen.dart';
import 'package:driver_app/features/verify/verify_screen.dart';
import 'package:driver_app/rfid/mock_rfid_reader.dart';
import 'package:driver_app/state/app_state.dart';
import 'package:flutter/material.dart';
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

/// The trip status dot pulses forever, so pumpAndSettle never returns; pump past every transition instead.
Future<void> settle(WidgetTester tester) async {
  await tester.pump();
  await tester.pump(const Duration(seconds: 1));
}

void main() {
  final bus = DriverBus(12, 'Bus 12', 'GJ-01-AB-1234', 40, 3, 'North route', [
    TripStop(31, 1, 'Oak Street', null, StopKind.regular, null, null),
    TripStop(33, 2, 'School gate', null, StopKind.school, null, null),
  ], [
    RosterStudent(101, 'Asha Kumar', '4', 31, 'Oak Street', 31, 'Oak Street', null, null, 'BusBoarding', true),
    RosterStudent(102, 'Dev Mehta', '5', null, null, null, null, 'No pickup stop is set', null, null, false),
  ]);
  Trip trip(TripState s) =>
      Trip(1, 12, 'Bus 12', 3, 'North route', TripDirection.toSchool, s, DateTime.now(), null, 0, const []);

  Future<AppState> pump(WidgetTester tester, TripState state) async {
    final api = FakeDriverApi()
      ..meAnswer = DriverHome(7, 'Ravi Shah', 'DRV-014', [bus], trip(state))
      ..profileAnswer = ApiException('Not found.', 404);
    final app = AppState(client: ApiClient(baseUrl: 'http://test'), api: api, store: _MemoryStore());
    await app.loadHome();
    await tester.pumpWidget(MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: app),
        Provider.value(value: RfidReaderFactory([MockRfidReader()])),
      ],
      child: MaterialApp(theme: buildTheme(), home: const HomeScreen()),
    ));
    await settle(tester);
    return app;
  }

  void phoneSize(WidgetTester tester) {
    tester.view.physicalSize = const Size(360, 800);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
  }

  testWidgets('active trip: verify and emergency are full-width buttons, no floating button', (tester) async {
    await pump(tester, TripState.active);
    expect(find.byKey(const Key('open-verify')), findsOneWidget);
    expect(find.byKey(const Key('open-emergency')), findsOneWidget);
    expect(find.byType(FloatingActionButton), findsNothing);
  });

  testWidgets('paused trip: no verify button, emergency still there', (tester) async {
    await pump(tester, TripState.paused);
    expect(find.byKey(const Key('open-verify')), findsNothing);
    expect(find.byKey(const Key('open-emergency')), findsOneWidget);
  });

  testWidgets('narrow phone: dashboard and verify screen lay out without errors', (tester) async {
    phoneSize(tester);
    await pump(tester, TripState.active);
    expect(tester.takeException(), isNull);
    await tester.scrollUntilVisible(find.text('Dev Mehta'), 200);
    expect(tester.takeException(), isNull);

    await tester.tap(find.byKey(const Key('open-verify')));
    await settle(tester);
    expect(find.byType(VerifyScreen), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('the avatar is one accessible "My profile" button that opens the profile', (tester) async {
    final semantics = tester.ensureSemantics();
    await pump(tester, TripState.active);
    expect(find.semantics.byLabel('My profile'), findsOne);
    tester.semantics.tap(find.semantics.byLabel('My profile'));
    await settle(tester);
    expect(find.widgetWithText(AppBar, 'My profile'), findsOneWidget);
    semantics.dispose();
  });

  void screenSize(WidgetTester tester, Size size) {
    tester.view.physicalSize = size;
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
  }

  testWidgets('computer: the students sit beside the trip, not below it', (tester) async {
    screenSize(tester, const Size(1440, 900));
    await pump(tester, TripState.active);
    expect(tester.takeException(), isNull);
    final trip = tester.getTopLeft(find.text('Trip'));
    final students = tester.getTopLeft(find.text('Students (2)'));
    expect(students.dx, greaterThan(trip.dx + 400));
    // Same row; the trip card may still be finishing its 6 px fade-in slide.
    expect((students.dy - trip.dy).abs(), lessThan(10));
  });

  testWidgets('phone held sideways: two columns, no layout errors', (tester) async {
    screenSize(tester, const Size(740, 360));
    await pump(tester, TripState.active);
    expect(tester.takeException(), isNull);
    expect(tester.getTopLeft(find.text('Students (2)')).dx, greaterThan(tester.getTopLeft(find.text('Trip')).dx + 200));
  });

  testWidgets('phone and tablet: one column, students below the trip', (tester) async {
    for (final size in [const Size(360, 800), const Size(820, 1180)]) {
      screenSize(tester, size);
      await pump(tester, TripState.active);
      expect(tester.takeException(), isNull);
      await tester.scrollUntilVisible(find.text('Students (2)'), 200);
      final trip = tester.getTopLeft(find.text('Trip', skipOffstage: false));
      final students = tester.getTopLeft(find.text('Students (2)'));
      expect((students.dx - trip.dx).abs(), lessThan(4), reason: '$size');
      expect(students.dy, greaterThan(trip.dy), reason: '$size');
    }
  });

  testWidgets('the avatar opens the profile', (tester) async {
    await pump(tester, TripState.active);
    await tester.tap(find.byKey(const Key('open-profile')));
    await settle(tester);
    expect(find.widgetWithText(AppBar, 'My profile'), findsOneWidget);
  });

}
