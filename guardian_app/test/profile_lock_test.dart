import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:guardian_app/main.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// Only the school office changes a guardian's profile photo and face photos: the app offers no control for it and
/// tells the guardian to ask the office instead.
void main() {
  final student = {
    'studentId': 4,
    'fullName': 'Mira Rao',
    'grade': '3A',
    'relationship': 'Mother',
    'isAuthorizedForPickup': true,
    'hasPhoto': false,
    'safetyStatus': 'AtSchool',
  };
  final profile = {
    'guardianId': 1,
    'fullName': 'Asha Rao',
    'email': 'asha@example.test',
    'phone': '9820011111',
    'faceRegistered': false,
    'hasPhoto': true,
    'students': [student],
  };
  final calls = <String>[];

  http.Response json(Object body, [int status = 200]) =>
      http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});

  http.Response handle(http.Request r) {
    calls.add('${r.method} ${r.url.path}');
    final p = r.url.path;
    if (p == '/api/auth/guardian/login') {
      return json({
        'challengeToken': '11111111-1111-1111-1111-111111111111',
        'expiresAtUtc': DateTime.now().toUtc().add(const Duration(minutes: 5)).toIso8601String(),
        'codeLength': 6,
        'resendAvailableInSeconds': 60,
        'resendsRemaining': 3,
        'maskedEmail': 'a***@example.test',
        'stage': 'OtpRequired',
      });
    }
    if (p == '/api/auth/guardian/verify-otp') {
      return json({'stage': 'Authenticated', 'session': {'token': 'jwt', 'fullName': 'Asha Rao'}, 'deviceToken': 'device-secret'});
    }
    if (p == '/api/me/profile') return json(profile);
    if (p == '/api/me/dashboard') {
      return json({
        'guardianName': 'Asha Rao',
        'today': '2026-11-29',
        'childrenCount': 1,
        'presentToday': 1,
        'lateToday': 0,
        'atSchool': 1,
        'onBus': 0,
        'leftSchoolOrHome': 0,
        'unreadNotifications': 0,
        'pendingPickups': 0,
        'children': [student],
        'recentEvents': [],
      });
    }
    if (p == '/api/me/notifications' || p == '/api/me/pickups') return json([]);
    if (p == '/api/me/trusted-devices') return json({'deviceToken': 'x'});
    return json({'message': 'not faked: $p'}, 404);
  }

  Future<void> settle(WidgetTester t, [int ms = 1500]) async {
    for (var i = 0; i < ms ~/ 100; i++) {
      await t.pump(const Duration(milliseconds: 100));
    }
  }

  testWidgets('no photo or face controls; the guardian is sent to the school office', (t) async {
    FlutterSecureStorage.setMockInitialValues({});
    final errors = <String>[];
    final previous = FlutterError.onError;
    FlutterError.onError = (d) => errors.add(d.exceptionAsString());
    addTearDown(() => FlutterError.onError = previous);
    t.view.physicalSize = const Size(430, 2000);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.reset);

    await http.runWithClient(() async {
      await t.pumpWidget(const ChildGuardApp());
      await settle(t, 3000);
      await t.enterText(find.widgetWithText(TextField, 'Contact number'), '9820011111');
      await t.enterText(find.widgetWithText(TextField, 'Password'), 'Chosen@2026');
      await t.tap(find.text('Sign in'));
      await settle(t);
      await t.enterText(find.byType(TextField).first, '123456');
      await t.tap(find.widgetWithText(ElevatedButton, 'Verify OTP'));
      await settle(t, 2500);

      // Dashboard: the face alert points at the office and offers no register button.
      expect(find.text('Face not registered'), findsOneWidget);
      expect(find.text('Ask the school office to register your face before you collect a child.'), findsOneWidget);
      expect(find.text('Register now'), findsNothing);

      await t.tap(find.text('Profile').last);
      await settle(t, 1500);

      expect(find.text('Ask the school office to register your face'), findsOneWidget);
      for (final control in ['Change photo', 'Remove photo', 'Add photo', 'Register your face']) {
        expect(find.text(control), findsNothing, reason: control);
      }
      expect(find.bySemanticsLabel('Change photo'), findsNothing);
    }, () => MockClient((r) async => handle(r)));

    expect(calls.where((c) => c.startsWith('POST /api/me/photo') || c.contains('face-')), isEmpty);
    // The test font is wider than the real one, so overflow warnings are expected (as in app_flow_test); nothing else is.
    final real = errors.where((e) => !e.contains('overflowed')).toList();
    expect(real, isEmpty, reason: real.join(String.fromCharCode(10)));
  });
}
