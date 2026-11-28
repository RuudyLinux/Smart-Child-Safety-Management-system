import 'dart:async';

import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/location/location_source.dart';
import 'package:driver_app/location/location_tracker.dart';
import 'package:flutter_test/flutter_test.dart';

class FakeSource implements LocationSource {
  LocationAccess access = LocationAccess.granted;
  StreamController<GpsFix>? controller;
  int stops = 0;

  @override
  Future<LocationAccess> ensureAccess() async => access;

  @override
  Stream<GpsFix> start() {
    controller = StreamController<GpsFix>();
    return controller!.stream;
  }

  @override
  Future<void> stop() async {
    stops++;
    await controller?.close();
  }

  @override
  Future<void> openSettings() async {}

  @override
  Future<GpsFix?> currentFix() async => null;

  void emit(GpsFix f) => controller!.add(f);
}

void main() {
  late FakeSource source;
  late DateTime now;
  late List<(int, List<GpsFix>)> uploads;
  late List<Object> answers; // per upload call: null => ok, or an exception
  late LocationTracker t;

  GpsFix fix(int secondsAfterStart, {double lat = 21.1702, double lon = 72.8311, double acc = 8}) =>
      GpsFix(recordedAt: DateTime.utc(2026, 11, 6, 4, 30).add(Duration(seconds: secondsAfterStart)), latitude: lat, longitude: lon, accuracy: acc);

  setUp(() {
    source = FakeSource();
    now = DateTime.utc(2026, 11, 6, 4, 30);
    uploads = [];
    answers = [];
    t = LocationTracker(
      source: source,
      upload: (trip, fixes) async {
        uploads.add((trip, List.of(fixes)));
        if (answers.isNotEmpty) {
          final a = answers.removeAt(0);
          if (a is Exception) throw a;
        }
      },
      now: () => now,
      autoUpload: false,
    );
  });

  Future<void> settle() => Future<void>.delayed(Duration.zero);

  test('starts acquiring, goes live on a fix, and keeps fixes until uploaded', () async {
    await t.start(9);
    expect(t.status, GpsStatus.acquiring);
    source.emit(fix(0));
    await settle();
    expect(t.status, GpsStatus.live);
    expect(t.waiting, 1);
    await t.flush();
    expect(uploads.single.$1, 9);
    expect(t.waiting, 0);
  });

  test('samples every 10 s or 25 m, whichever comes first', () async {
    await t.start(9);
    source
      ..emit(fix(0))
      ..emit(fix(3)) // 3 s, same place: skipped
      ..emit(fix(5, lat: 21.1705)) // ~33 m moved: kept
      ..emit(fix(7, lat: 21.1705)) // skipped
      ..emit(fix(16, lat: 21.1705)); // 11 s since last kept: kept
    await settle();
    expect(t.waiting, 3);
  });

  test('original timestamps are sent, never the upload time', () async {
    await t.start(9);
    source.emit(fix(0));
    await settle();
    now = now.add(const Duration(minutes: 5));
    await t.flush();
    expect(uploads.single.$2.single.recordedAt, DateTime.utc(2026, 11, 6, 4, 30));
  });

  test('no connection: fixes wait, status says so, next flush sends them', () async {
    await t.start(9);
    source.emit(fix(0));
    await settle();
    answers.add(ApiException('No connection', 0));
    await t.flush();
    expect(t.waiting, 1);
    expect(t.status, GpsStatus.uploadFailing);
    await t.flush();
    expect(t.waiting, 0);
    expect(uploads.length, 2);
    expect(t.status, GpsStatus.live);
  });

  test('uploads in batches of at most 100', () async {
    await t.start(9);
    for (var i = 0; i < 250; i++) {
      source.emit(fix(i * 11));
    }
    await settle();
    await t.flush();
    expect(uploads.map((u) => u.$2.length), [100, 100, 50]);
  });

  test('goes stale when fixes stop arriving', () async {
    await t.start(9);
    source.emit(fix(0));
    await settle();
    now = now.add(const Duration(seconds: 61));
    t.refresh();
    expect(t.status, GpsStatus.stale);
  });

  test('permission problems are reported and nothing is tracked', () async {
    source.access = LocationAccess.deniedForever;
    await t.start(9);
    expect(t.status, GpsStatus.permissionNeeded);
    expect(source.controller, isNull);
    source.access = LocationAccess.serviceDisabled;
    await t.start(9);
    expect(t.status, GpsStatus.serviceDisabled);
  });

  test('foreground-only permission still tracks but warns', () async {
    source.access = LocationAccess.foregroundOnly;
    await t.start(9);
    expect(t.backgroundAllowed, isFalse);
    source.emit(fix(0));
    await settle();
    expect(t.status, GpsStatus.live);
  });

  test('stop flushes what is waiting, then stops the GPS', () async {
    await t.start(9);
    source.emit(fix(0));
    await settle();
    await t.stop();
    expect(uploads.single.$2.length, 1);
    expect(source.stops, 1);
    expect(t.status, GpsStatus.off);
  });

  test('a trip the server no longer accepts stops tracking and says how many fixes were not sent', () async {
    await t.start(9);
    source.emit(fix(0));
    await settle();
    answers.add(ApiException('This trip has ended.', 400));
    await t.flush();
    expect(t.status, GpsStatus.off);
    expect(t.lastError, contains('1'));
  });

  test('starting again for the same trip keeps the existing session', () async {
    await t.start(9);
    final first = source.controller;
    await t.start(9);
    expect(source.controller, same(first));
  });
}
