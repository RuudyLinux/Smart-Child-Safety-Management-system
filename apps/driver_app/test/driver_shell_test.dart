import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/core/theme.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/emergency/emergency_screen.dart';
import 'package:driver_app/router.dart';
import 'package:driver_app/features/verify/verify_screen.dart';
import 'package:driver_app/rfid/mock_rfid_reader.dart';
import 'package:driver_app/state/app_state.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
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
  await tester.pump(const Duration(seconds: 1));
}

void main() {
  final bus = DriverBus(12, 'Bus 12', 'GJ-01-AB-1234', 40, 3, 'North route', [
    TripStop(31, 1, 'Oak Street', null, StopKind.regular, null, null),
    TripStop(33, 2, 'School gate', null, StopKind.school, null, null),
  ], [
    RosterStudent(101, 'Asha Kumar', '4', 31, 'Oak Street', 31, 'Oak Street', null, null, 'BusBoarding', true),
    RosterStudent(102, 'Dev Mehta', '5', null, null, null, null, 'No pickup stop is set', null, null, false),
    RosterStudent(103, 'Riya Shah', '2', 31, 'Oak Street', 31, 'Oak Street', null, null, null, false),
  ]);
  Trip trip(TripState s) =>
      Trip(1, 12, 'Bus 12', 3, 'North route', TripDirection.toSchool, s, DateTime.now(), null, 0, const []);

  late GoRouter router;
  late AppState app;

  Future<void> pump(WidgetTester tester, {TripState? state, Size size = const Size(400, 860), String start = Paths.home}) async {
    tester.view.physicalSize = size;
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final api = FakeDriverApi()
      ..meAnswer = DriverHome(7, 'Ravi Shah', 'DRV-014', [bus], state == null ? null : trip(state))
      ..profileAnswer = ApiException('Not found.', 404);
    app = AppState(client: ApiClient(baseUrl: 'http://test'), api: api, store: _MemoryStore())
      ..driverName = 'Ravi Shah'
      ..employeeCode = 'DRV-014'
      ..status = AuthStatus.signedIn;
    router = buildRouter(app, initialLocation: start);
    addTearDown(router.dispose);
    await app.loadHome();
    await tester.pumpWidget(MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: app),
        Provider.value(value: RfidReaderFactory([MockRfidReader()])),
      ],
      child: MaterialApp.router(theme: buildTheme(), routerConfig: router),
    ));
    await settle(tester);
  }

  Future<void> go(WidgetTester tester, String label) async {
    await tester.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
    await settle(tester);
  }

  testWidgets('phone: bottom bar with Home, Students, Verify and Profile', (tester) async {
    await pump(tester, state: TripState.active);
    expect(find.byKey(const Key('nav-bar')), findsOneWidget);
    for (final label in ['Home', 'Students', 'Verify', 'Profile']) {
      expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(label)), findsOneWidget);
    }
    expect(tester.takeException(), isNull);
  });

  testWidgets('tablet: side rail; computer: sidebar with the driver', (tester) async {
    await pump(tester, state: TripState.active, size: const Size(820, 1180));
    expect(find.byKey(const Key('nav-rail')), findsOneWidget);
    expect(find.byKey(const Key('nav-bar')), findsNothing);

    await pump(tester, state: TripState.active, size: const Size(1440, 900));
    expect(find.byKey(const Key('nav-sidebar')), findsOneWidget);
    expect(find.text('ID DRV-014'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('Verify student on Home opens the Verify section', (tester) async {
    await pump(tester, state: TripState.active);
    await tester.tap(find.byKey(const Key('open-verify')));
    await settle(tester);
    expect(find.byType(VerifyScreen), findsOneWidget);
    expect(find.widgetWithText(AppBar, 'Verify'), findsOneWidget);
  });

  testWidgets('Verify without a running trip explains and leads back to Home', (tester) async {
    await pump(tester);
    await go(tester, 'Verify');
    expect(find.byType(VerifyScreen), findsNothing);
    expect(find.text('No trip running'), findsOneWidget);
    await tester.tap(find.text('Go to Home'));
    await settle(tester);
    expect(find.widgetWithText(AppBar, 'Home'), findsOneWidget);
  });

  testWidgets('a paused trip cannot be verified', (tester) async {
    await pump(tester, state: TripState.paused);
    await go(tester, 'Verify');
    expect(find.text('Trip paused'), findsOneWidget);
  });

  testWidgets('SOS is in the top bar of every section except Home, and opens Emergency', (tester) async {
    await pump(tester, state: TripState.active);
    expect(find.byKey(const Key('bar-emergency')), findsNothing);
    expect(find.byKey(const Key('open-emergency')), findsOneWidget);
    for (final label in ['Students', 'Verify', 'Profile']) {
      await go(tester, label);
      expect(find.byKey(const Key('bar-emergency')), findsOneWidget, reason: label);
    }
    await tester.tap(find.byKey(const Key('bar-emergency')));
    await settle(tester);
    expect(find.byType(EmergencyScreen), findsOneWidget);
  });

  testWidgets('Students: search and filters narrow the list', (tester) async {
    await pump(tester, state: TripState.active);
    await go(tester, 'Students');
    expect(find.text('Students (3)'), findsOneWidget);

    await tester.tap(find.text('On bus (1)'));
    await settle(tester);
    expect(find.text('Students (1)'), findsOneWidget);
    expect(find.text('Asha Kumar'), findsOneWidget);

    await tester.tap(find.text('All (3)'));
    await tester.enterText(find.byKey(const Key('student-search')), 'riya');
    await settle(tester);
    expect(find.text('Students (1)'), findsOneWidget);
    expect(find.text('Riya Shah'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('student-search')), 'nobody');
    await settle(tester);
    expect(find.text('No student matches.'), findsOneWidget);
  });

  testWidgets('Profile section shows the driver under the menu top bar', (tester) async {
    await pump(tester, state: TripState.active);
    await go(tester, 'Profile');
    expect(find.widgetWithText(AppBar, 'Profile'), findsOneWidget);
    expect(find.widgetWithText(AppBar, 'My profile'), findsNothing);
    expect(find.text('Ravi Shah'), findsWidgets);
  });

  testWidgets('every section lays out on a small phone, a phone sideways and a computer', (tester) async {
    for (final size in [const Size(320, 640), const Size(740, 360), const Size(1440, 900)]) {
      await pump(tester, state: TripState.active, size: size);
      for (final i in [0, 1, 2, 3]) {
        final nav = find.byType(NavigationBar).evaluate().isNotEmpty ? find.byType(NavigationBar) : find.byType(NavigationRail);
        await tester.tap(find.descendant(of: nav, matching: find.text(['Home', 'Students', 'Verify', 'Profile'][i])));
        await settle(tester);
        expect(tester.takeException(), isNull, reason: '$size tab $i');
      }
    }
  });

  // What the browser's address bar shows.
  String location() => router.routeInformationProvider.value.uri.toString();

  testWidgets('each section has its own address', (tester) async {
    await pump(tester, state: TripState.active);
    expect(location(), Paths.home);
    for (final (label, path) in [('Students', Paths.students), ('Verify', Paths.verify), ('Profile', Paths.profile)]) {
      await go(tester, label);
      expect(location(), path);
    }
  });

  testWidgets('opening an address directly shows that section (reload, shared link)', (tester) async {
    await pump(tester, state: TripState.active, start: Paths.students);
    expect(find.text('Students (3)'), findsOneWidget);
    expect(find.widgetWithText(AppBar, 'Students'), findsOneWidget);
  });

  testWidgets('back closes Emergency and returns to the section it was opened from', (tester) async {
    await pump(tester, state: TripState.active);
    await go(tester, 'Students');
    await tester.tap(find.byKey(const Key('bar-emergency')));
    await settle(tester);
    expect(location(), Paths.emergency);
    await tester.tap(find.byType(BackButton));
    await settle(tester);
    expect(location(), Paths.students);
    expect(find.byType(EmergencyScreen), findsNothing);
  });

  testWidgets('phone back on another section goes to Home first', (tester) async {
    await pump(tester, state: TripState.active);
    await go(tester, 'Profile');
    await tester.binding.handlePopRoute();
    await settle(tester);
    expect(location(), Paths.home);
  });

  testWidgets('signed out: every address leads to sign-in, then back to the page asked for', (tester) async {
    await pump(tester, state: TripState.active, start: Paths.students);
    app.status = AuthStatus.needsSignIn;
    app.notifyListeners();
    await settle(tester);
    expect(router.routerDelegate.currentConfiguration.uri.path, Paths.signIn);
    app.status = AuthStatus.signedIn;
    app.notifyListeners();
    await settle(tester);
    expect(location(), Paths.students);
  });

  testWidgets('an unknown address offers a way home', (tester) async {
    await pump(tester, state: TripState.active, start: '/nowhere');
    expect(find.text('This page does not exist.'), findsOneWidget);
    await tester.tap(find.text('Go to Home'));
    await settle(tester);
    expect(location(), Paths.home);
  });
}
