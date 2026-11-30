import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/core/theme.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/profile/profile_screen.dart';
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

DriverProfile profile({List<DriverProfileBus>? buses, DateTime? licenceExpires}) => DriverProfile.fromJson({
      'driverId': 7,
      'fullName': 'Ravi Shah',
      'employeeCode': 'DRV-014',
      'phone': '9000000001',
      'email': 'ravi@school.test',
      'address': {'line1': '12 Park Road', 'city': 'Surat', 'postalCode': '395007'},
      'licenseNumber': 'GJ01-2020',
      'licenseCategory': 'HTV',
      'licenseExpiresOn': licenceExpires == null
          ? '2030-01-31'
          : '${licenceExpires.year.toString().padLeft(4, '0')}-${licenceExpires.month.toString().padLeft(2, '0')}-${licenceExpires.day.toString().padLeft(2, '0')}',
      'joinedOn': '2022-06-01',
      'emergencyContactName': 'Meena Shah',
      'emergencyContactPhone': '9000000002',
      'hasPhoto': false,
      'buses': [
        for (final b in buses ?? [DriverProfileBus(12, 'Bus 12', 'GJ-01-AB-1234', 'North route')])
          {'busId': b.busId, 'busNumber': b.busNumber, 'registrationNumber': b.registrationNumber, 'routeName': b.routeName},
      ],
    });

void main() {
  late FakeDriverApi api;
  late AppState app;

  Future<void> pump(WidgetTester tester) async {
    // Tall enough that the lazily built list shows every card.
    tester.view.physicalSize = const Size(800, 2400);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(ChangeNotifierProvider.value(
      value: app,
      child: MaterialApp(
        theme: buildTheme(),
        home: Builder(
          builder: (c) => Scaffold(
            body: Center(
              child: TextButton(
                onPressed: () => Navigator.of(c).push(MaterialPageRoute(builder: (_) => const ProfileScreen())),
                child: const Text('open'),
              ),
            ),
          ),
        ),
      ),
    ));
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
  }

  setUp(() {
    api = FakeDriverApi();
    app = AppState(client: ApiClient(baseUrl: 'http://test'), api: api, store: _MemoryStore())
      ..driverName = 'Ravi Shah'
      ..employeeCode = 'DRV-014';
  });

  testWidgets('shows the driver record read-only', (tester) async {
    api.profileAnswer = profile();
    await pump(tester);
    expect(find.text('Ravi Shah'), findsOneWidget);
    expect(find.text('ID DRV-014'), findsOneWidget);
    expect(find.textContaining('Bus 12'), findsOneWidget);
    expect(find.text('GJ01-2020'), findsOneWidget);
    expect(find.text('12 Park Road, Surat, 395007'), findsOneWidget);
    expect(find.text('Details are managed by the school office.'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    expect(find.byIcon(Icons.edit), findsNothing);
    expect(find.byIcon(Icons.edit_outlined), findsNothing);
  });

  test('licence state: expired, expiring within 30 days, fine, unknown', () {
    final today = DateTime(2026, 11, 29);
    expect(licenceState(DateTime(2026, 11, 28), today), 'expired');
    expect(licenceState(DateTime(2026, 11, 29), today), 'soon');
    expect(licenceState(DateTime(2026, 12, 29), today), 'soon');
    expect(licenceState(DateTime(2026, 12, 30), today), 'ok');
    expect(licenceState(null, today), 'none');
  });

  testWidgets('an expired licence is flagged', (tester) async {
    api.profileAnswer = profile(licenceExpires: DateTime.now().subtract(const Duration(days: 3)));
    await pump(tester);
    expect(find.text('Expired'), findsOneWidget);
  });

  testWidgets('a licence expiring soon is flagged', (tester) async {
    api.profileAnswer = profile(licenceExpires: DateTime.now().add(const Duration(days: 10)));
    await pump(tester);
    expect(find.text('Expires soon'), findsOneWidget);
  });

  testWidgets('server without the profile endpoint: name still shown, details could not be loaded', (tester) async {
    api.profileAnswer = ApiException('Not found.', 404);
    await pump(tester);
    expect(find.text('Ravi Shah'), findsOneWidget);
    expect(find.textContaining('could not be loaded'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('a driver without a bus sees that plainly', (tester) async {
    api.profileAnswer = profile(buses: const []);
    await pump(tester);
    expect(find.text('No bus assigned'), findsOneWidget);
  });

  testWidgets('change password: a refusal shows the server message', (tester) async {
    api.profileAnswer = profile();
    api.changePasswordAnswer = ApiException('Current password is incorrect.', 400);
    await pump(tester);
    await tester.tap(find.text('Change password'));
    await tester.pumpAndSettle();
    await tester.enterText(find.widgetWithText(TextFormField, 'Current password'), 'Wrong123');
    await tester.enterText(find.widgetWithText(TextFormField, 'New password'), 'Driver456');
    await tester.enterText(find.widgetWithText(TextFormField, 'Repeat the new password'), 'Driver456');
    await tester.tap(find.widgetWithText(FilledButton, 'Change password'));
    await tester.pumpAndSettle();
    expect(find.text('Current password is incorrect.'), findsOneWidget);
    expect(api.passwordChanges, [('Wrong123', 'Driver456')]);
  });

  testWidgets('change password: success returns to the profile with a confirmation', (tester) async {
    api.profileAnswer = profile();
    await pump(tester);
    await tester.tap(find.text('Change password'));
    await tester.pumpAndSettle();
    await tester.enterText(find.widgetWithText(TextFormField, 'Current password'), 'Driver123');
    await tester.enterText(find.widgetWithText(TextFormField, 'New password'), 'Driver456');
    await tester.enterText(find.widgetWithText(TextFormField, 'Repeat the new password'), 'Driver456');
    await tester.tap(find.widgetWithText(FilledButton, 'Change password'));
    await tester.pumpAndSettle();
    expect(find.text('Password changed.'), findsOneWidget);
    expect(find.widgetWithText(AppBar, 'My profile'), findsOneWidget);
  });

  testWidgets('change password: weak new password is refused before sending', (tester) async {
    api.profileAnswer = profile();
    await pump(tester);
    await tester.tap(find.text('Change password'));
    await tester.pumpAndSettle();
    await tester.enterText(find.widgetWithText(TextFormField, 'Current password'), 'Driver123');
    await tester.enterText(find.widgetWithText(TextFormField, 'New password'), 'short');
    await tester.enterText(find.widgetWithText(TextFormField, 'Repeat the new password'), 'short');
    await tester.tap(find.widgetWithText(FilledButton, 'Change password'));
    await tester.pumpAndSettle();
    expect(find.text('At least 8 characters.'), findsOneWidget);
    expect(api.passwordChanges, isEmpty);
  });

  testWidgets('sign out from the profile', (tester) async {
    api.profileAnswer = profile();
    await pump(tester);
    await tester.ensureVisible(find.widgetWithText(OutlinedButton, 'Sign out'));
    await tester.tap(find.widgetWithText(OutlinedButton, 'Sign out'));
    await tester.pumpAndSettle();
    expect(app.status, AuthStatus.needsSignIn);
    expect(find.byType(ProfileScreen), findsNothing);
  });
}
