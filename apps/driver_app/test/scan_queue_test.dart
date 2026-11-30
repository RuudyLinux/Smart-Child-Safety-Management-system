import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/features/verify/verify_controller.dart';
import 'package:driver_app/offline/scan_queue.dart';
import 'package:driver_app/core/theme.dart';
import 'package:driver_app/offline/saved_scans_card.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'fake_api.dart';

void main() {
  late FakeDriverApi api;
  late MemoryScanQueueStore store;
  late ScanQueue queue;

  QueuedScan scan(String id, {DateTime? at}) => QueuedScan(
      scanId: id, tripId: 1, cardUid: 'AABBCC11', stopId: 33, stopName: 'School gate', recordedAt: at ?? DateTime.utc(2026, 12, 1, 3, 10));

  setUp(() {
    api = FakeDriverApi();
    store = MemoryScanQueueStore();
    queue = ScanQueue(api: api, store: store, retryEvery: const Duration(hours: 1), now: () => DateTime.utc(2026, 12, 1, 4));
  });
  tearDown(() => queue.dispose());

  group('verify controller', () {
    test('no connection at a school stop: saved on the phone, never shown as success', () async {
      final c = VerifyController(api, tripId: 1, queue: queue);
      api.scanAnswers.add(offline());
      await c.submitCard('AABBCC11', 33, schoolStop: true, stopName: 'School gate');
      expect(c.stage, VerifyStage.queued);
      expect(c.showSuccess, isFalse);
      expect(queue.pending.single.cardUid, 'AABBCC11');
      expect(queue.pending.single.scanId, api.scans.single.scanId, reason: 'the same scan id, so a resend cannot record twice');
      expect(queue.pending.single.recordedAt, api.scans.single.recordedAt, reason: 'the tap time, not the send time');
      expect(store.saved, hasLength(1), reason: 'kept across app restarts');
    });

    test('no connection at a home stop: an error, nothing saved (the face check needs the server)', () async {
      final c = VerifyController(api, tripId: 1, queue: queue);
      api.scanAnswers.add(offline());
      await c.submitCard('AABBCC11', 31, schoolStop: false, stopName: 'Oak Street');
      expect(c.stage, VerifyStage.error);
      expect(c.error, contains('cannot be saved for later'));
      expect(queue.isEmpty, isTrue);
    });

    test('a refusal from the server is never queued', () async {
      final c = VerifyController(api, tripId: 1, queue: queue);
      api.scanAnswers.add(ApiException('Card not found.', 400));
      await c.submitCard('AABBCC11', 33, schoolStop: true, stopName: 'School gate');
      expect(c.stage, VerifyStage.error);
      expect(queue.isEmpty, isTrue);
    });
  });

  test('sync sends scans as offline with the tap time; recorded ones become Synced', () async {
    await queue.add(scan('s1'));
    api.scanAnswers.add(handover(HandoverState.authorized, event: 'SchoolArrival'));
    await queue.syncNow();
    expect(api.scans.single.offline, isTrue);
    expect(api.scans.single.recordedAt, DateTime.utc(2026, 12, 1, 3, 10));
    expect(queue.synced.single.studentName, 'Asha');
    expect(queue.pending, isEmpty);
  });

  test('still offline: stays pending and stops at the first one', () async {
    await queue.add(scan('s1'));
    await queue.add(scan('s2'));
    api.scanAnswers.add(offline());
    await queue.syncNow();
    expect(queue.pending, hasLength(2));
    expect(api.scans, hasLength(1));
  });

  test('server refusal: Failed with the reason, and can be dismissed', () async {
    await queue.add(scan('s1'));
    api.scanAnswers.add(handover(HandoverState.rejected, code: 'TRIP_NOT_ACTIVE', message: 'This trip has ended.'));
    await queue.syncNow();
    expect(queue.failed.single.message, 'This trip has ended.');
    await queue.dismiss('s1');
    expect(queue.isEmpty, isTrue);
  });

  test('server error (5xx): kept for a later try', () async {
    await queue.add(scan('s1'));
    api.scanAnswers.add(ApiException('Server error', 503));
    await queue.syncNow();
    expect(queue.pending, hasLength(1));
  });

  test('the same scan is never queued twice', () async {
    await queue.add(scan('s1'));
    await queue.add(scan('s1'));
    expect(queue.scans, hasLength(1));
  });

  test('after a restart: pending and failed come back, synced from earlier days are dropped', () async {
    store.saved = [
      scan('old', at: DateTime.utc(2026, 11, 29, 3)).copyWith(status: QueuedScanStatus.synced),
      scan('today', at: DateTime.utc(2026, 12, 1, 3)).copyWith(status: QueuedScanStatus.synced),
      scan('p'),
      scan('f').copyWith(status: QueuedScanStatus.failed, message: 'x'),
    ];
    await queue.load();
    expect(queue.scans.map((s) => s.scanId), ['today', 'p', 'f']);
  });

  test('JSON round trip keeps every field', () {
    final s = scan('s1').copyWith(status: QueuedScanStatus.failed, studentName: 'Asha', message: 'why');
    final back = QueuedScan.fromJson(s.toJson());
    expect(back.toJson(), s.toJson());
    expect(back.maskedUid, '•••• CC11');
  });

  testWidgets('Home card: shows the counts, and Send now settles pending scans', (tester) async {
    await queue.add(scan('s1'));
    await tester.pumpWidget(ChangeNotifierProvider<ScanQueue?>.value(
      value: queue,
      child: MaterialApp(theme: buildTheme(), home: const Scaffold(body: SingleChildScrollView(child: SavedScansCard()))),
    ));
    expect(find.text('1 pending sync · 0 synced · 0 failed'), findsOneWidget);
    expect(find.textContaining('Pending sync'), findsOneWidget);
    api.scanAnswers.add(handover(HandoverState.authorized, event: 'SchoolArrival'));
    await tester.tap(find.byKey(const Key('send-saved-scans')));
    await tester.pumpAndSettle();
    expect(find.text('0 pending sync · 1 synced · 0 failed'), findsOneWidget);
    expect(find.text('Asha'), findsOneWidget);
    expect(find.byKey(const Key('send-saved-scans')), findsNothing);
  });
}
