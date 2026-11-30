import 'package:driver_app/core/api_client.dart';
import 'package:driver_app/core/session_store.dart';
import 'package:driver_app/data/models.dart';
import 'package:driver_app/location/location_source.dart';
import 'package:driver_app/location/location_tracker.dart';
import 'package:driver_app/state/app_state.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fake_api.dart';
import 'location_tracker_test.dart' show FakeSource;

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
  DriverHome? homeAnswer;
  final List<String> calls = [];

  @override
  Future<DriverHome> me() async => homeAnswer!;

  @override
  Future<Trip> endTrip(int tripId) async {
    calls.add('end');
    return Trip(tripId, 5, 'B-05', 3, null, TripDirection.toSchool, TripState.completed, null, null, 0, const []);
  }

  @override
  Future<void> uploadLocations(int tripId, List<dynamic> fixes) async => calls.add('upload ${fixes.length}');
}

void main() {
  final bus = DriverBus(5, 'B-05', null, 40, 3, 'North', const [], const []);
  Trip trip(TripState s) => Trip(9, 5, 'B-05', 3, 'North', TripDirection.toSchool, s, DateTime.now(), null, 0, const []);

  late _Api api;
  late FakeSource source;
  late LocationTracker tracker;
  late AppState app;

  setUp(() {
    api = _Api();
    source = FakeSource();
    tracker = LocationTracker(source: source, upload: api.uploadLocations, autoUpload: false);
    app = AppState(client: ApiClient(baseUrl: 'http://x'), api: api, store: _Store(), tracker: tracker);
  });

  test('GPS starts when the server reports an open trip (also paused) and stops when there is none', () async {
    api.homeAnswer = DriverHome(7, 'Ravi', 'D7', [bus], trip(TripState.paused));
    await app.loadHome();
    expect(tracker.running, isTrue);
    expect(tracker.tripId, 9);

    api.homeAnswer = DriverHome(7, 'Ravi', 'D7', [bus], null);
    await app.loadHome();
    expect(tracker.running, isFalse);
    expect(tracker.status, GpsStatus.off);
  });

  test('ending a trip sends waiting positions before the trip closes', () async {
    api.homeAnswer = DriverHome(7, 'Ravi', 'D7', [bus], trip(TripState.active));
    await app.loadHome();
    source.emit(GpsFix(recordedAt: DateTime.now().toUtc(), latitude: 21.17, longitude: 72.83, accuracy: 8));
    await Future<void>.delayed(Duration.zero);
    api.homeAnswer = DriverHome(7, 'Ravi', 'D7', [bus], null);

    await app.endTrip();

    expect(api.calls.take(2), ['upload 1', 'end']);
    expect(tracker.running, isFalse);
  });
}
