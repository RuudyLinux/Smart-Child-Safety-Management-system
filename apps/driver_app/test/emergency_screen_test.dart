import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/data/emergency.dart';
import 'package:driver_app/features/emergency/emergency_screen.dart';
import 'package:driver_app/state/app_state.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'fake_api.dart';

class _Store implements SessionStore {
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

class _Api extends FakeDriverApi {
  final List<Map<String, dynamic>> sent = [];
  Object answer = ApiException('No connection', 0);

  @override
  Future<EmergencyReport> reportEmergency(Map<String, dynamic> body) async {
    sent.add(body);
    final a = answer;
    if (a is Exception) throw a;
    return a as EmergencyReport;
  }
}

void main() {
  Future<_Api> pump(WidgetTester tester) async {
    // A phone-sized screen, tall enough for the whole form.
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 2.5;
    addTearDown(tester.view.reset);
    final api = _Api();
    final app = AppState(client: ApiClient(baseUrl: 'http://x'), api: api, store: _Store());
    await tester.pumpWidget(ChangeNotifierProvider.value(value: app, child: const MaterialApp(home: EmergencyScreen())));
    return api;
  }

  testWidgets('call 112 comes first; nothing is sent without choosing a kind and confirming', (tester) async {
    final api = await pump(tester);
    expect(find.text('If anyone is in danger, call 112 now.'), findsOneWidget);
    expect(find.byKey(const Key('call-112')), findsOneWidget);
    expect(tester.widget<FilledButton>(find.byKey(const Key('send-emergency'))).onPressed, isNull);

    await tester.tap(find.byKey(const Key('kind-Medical')));
    await tester.pump();
    await tester.ensureVisible(find.byKey(const Key('send-emergency')));
    await tester.tap(find.byKey(const Key('send-emergency')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(api.sent, isEmpty);
  });

  testWidgets('without a connection the screen says NOT SENT YET, never sent', (tester) async {
    final api = await pump(tester);
    await tester.tap(find.byKey(const Key('kind-Accident')));
    await tester.pump();
    await tester.ensureVisible(find.byKey(const Key('send-emergency')));
    await tester.tap(find.byKey(const Key('send-emergency')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Send now'));
    await tester.pump();
    await tester.pump();
    expect(api.sent, hasLength(1));
    expect(find.textContaining('NOT SENT YET'), findsOneWidget);
    expect(find.byKey(const Key('emergency-sent')), findsNothing);
    // stop the retry timer
    await tester.pumpWidget(const SizedBox());
  });
}
