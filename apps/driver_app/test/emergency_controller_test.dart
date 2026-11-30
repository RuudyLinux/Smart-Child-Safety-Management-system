import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/data/emergency.dart';
import 'package:driver_app/features/emergency/emergency_controller.dart';
import 'package:driver_app/location/location_source.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fake_api.dart';

class _Api extends FakeDriverApi {
  final List<Object> answers = [];
  final List<Map<String, dynamic>> sent = [];
  final List<Object> statusAnswers = [];

  @override
  Future<EmergencyReport> reportEmergency(Map<String, dynamic> body) async {
    sent.add(body);
    final a = answers.removeAt(0);
    if (a is Exception) throw a;
    return a as EmergencyReport;
  }

  @override
  Future<EmergencyReport> getEmergency(int id) async => statusAnswers.removeAt(0) as EmergencyReport;
}

EmergencyReport report(String status) => EmergencyReport.fromJson({
      'emergencyId': 4, 'type': 'Medical', 'status': status, 'busNumber': 'B-05', 'receivedAt': '2026-11-06T04:30:00Z',
      'adminEmailsSent': 2, 'adminEmailsFailed': 0, 'guardiansNotified': 3,
    });

void main() {
  late _Api api;
  late EmergencyController c;
  GpsFix? fix = GpsFix(recordedAt: DateTime.utc(2026, 11, 6, 4, 29), latitude: 21.17, longitude: 72.83, accuracy: 9);

  setUp(() {
    api = _Api();
    c = EmergencyController(api, position: () async => fix, autoTimers: false);
  });

  test('sends type, description and position; shows sent only after the server confirms', () async {
    api.answers.add(report('Open'));
    final f = c.send(EmergencyKind.medical, 'Child fainted');
    expect(c.stage, EmergencyStage.sending);
    await f;
    expect(c.stage, EmergencyStage.sent);
    expect(c.report!.status, 'Open');
    final body = api.sent.single;
    expect(body['type'], 'Medical');
    expect(body['description'], 'Child fainted');
    expect(body['latitude'], 21.17);
    expect((body['clientReportId'] as String).length, 32);
  });

  test('no connection: keeps retrying with the SAME report id, never shows sent until confirmed', () async {
    api.answers.addAll([ApiException('No connection', 0), ApiException('No connection', 0), report('Open')]);
    await c.send(EmergencyKind.accident, null);
    expect(c.stage, EmergencyStage.retrying);
    await c.retry();
    expect(c.stage, EmergencyStage.retrying);
    await c.retry();
    expect(c.stage, EmergencyStage.sent);
    expect(api.sent.map((b) => b['clientReportId']).toSet().length, 1);
  });

  test('a refusal from the server is shown and not retried blindly', () async {
    api.answers.add(ApiException('Say briefly what happened.', 400));
    await c.send(EmergencyKind.other, '');
    expect(c.stage, EmergencyStage.failed);
    expect(c.error, 'Say briefly what happened.');
  });

  test('without a position the report is still sent', () async {
    fix = null;
    api.answers.add(report('Open'));
    await c.send(EmergencyKind.security, 'Stranger trying to board');
    expect(api.sent.single.containsKey('latitude'), isFalse);
    expect(c.stage, EmergencyStage.sent);
  });

  test('status refresh shows when the school acknowledged it', () async {
    api.answers.add(report('Open'));
    await c.send(EmergencyKind.medical, 'x');
    api.statusAnswers.add(report('Acknowledged'));
    await c.refresh();
    expect(c.report!.status, 'Acknowledged');
  });

  test('a new report after sending gets a new id', () async {
    api.answers.addAll([report('Open'), report('Open')]);
    await c.send(EmergencyKind.medical, 'a');
    c.reset();
    await c.send(EmergencyKind.medical, 'b');
    expect(api.sent[0]['clientReportId'], isNot(api.sent[1]['clientReportId']));
  });
}
