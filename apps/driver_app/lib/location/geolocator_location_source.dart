import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform, kIsWeb;
import 'package:flutter/material.dart' show Color;
import 'package:geolocator/geolocator.dart';

import 'location_source.dart';

/// The phone's own GPS. On Android it runs as a foreground service with a visible notification so tracking survives the
/// screen turning off; on iOS it uses the Location background mode (needs "Always" permission).
class GeolocatorLocationSource implements LocationSource {
  @override
  Future<LocationAccess> ensureAccess() async {
    if (!await Geolocator.isLocationServiceEnabled()) return LocationAccess.serviceDisabled;
    var p = await Geolocator.checkPermission();
    if (p == LocationPermission.denied) p = await Geolocator.requestPermission();
    // Ask once more for background use (iOS shows the "Always" upgrade; Android 10+ sends the driver to the setting).
    if (p == LocationPermission.whileInUse) p = await Geolocator.requestPermission();
    return switch (p) {
      LocationPermission.always => LocationAccess.granted,
      LocationPermission.whileInUse => LocationAccess.foregroundOnly,
      LocationPermission.deniedForever => LocationAccess.deniedForever,
      _ => LocationAccess.denied,
    };
  }

  LocationSettings _settings() {
    if (!kIsWeb && defaultTargetPlatform == TargetPlatform.android) {
      return AndroidSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: 0,
        intervalDuration: const Duration(seconds: 5),
        foregroundNotificationConfig: const ForegroundNotificationConfig(
          notificationTitle: 'Trip in progress',
          notificationText: 'Sharing bus location with the school',
          notificationChannelName: 'Bus trip location',
          enableWakeLock: true,
          setOngoing: true,
          color: Color(0xFF1F5FBF),
        ),
      );
    }
    if (!kIsWeb && defaultTargetPlatform == TargetPlatform.iOS) {
      return AppleSettings(
        accuracy: LocationAccuracy.best,
        activityType: ActivityType.automotiveNavigation,
        distanceFilter: 0,
        pauseLocationUpdatesAutomatically: false,
        allowBackgroundLocationUpdates: true,
        showBackgroundLocationIndicator: true,
      );
    }
    return const LocationSettings(accuracy: LocationAccuracy.high);
  }

  @override
  Stream<GpsFix> start() => Geolocator.getPositionStream(locationSettings: _settings()).map((p) => GpsFix(
        recordedAt: p.timestamp.toUtc(),
        latitude: p.latitude,
        longitude: p.longitude,
        accuracy: p.accuracy > 0 ? p.accuracy : null,
        speed: p.speed >= 0 ? p.speed : null,
        heading: p.heading >= 0 ? p.heading : null,
        isMocked: p.isMocked,
      ));

  // The stream subscription owns the platform listener; cancelling it stops the GPS and the foreground service.
  @override
  Future<void> stop() async {}

  @override
  Future<GpsFix?> currentFix() async {
    try {
      final p = await Geolocator.checkPermission();
      if (p == LocationPermission.denied || p == LocationPermission.deniedForever) return null;
      final pos = await Geolocator.getCurrentPosition(
          locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: Duration(seconds: 8)));
      return GpsFix(
          recordedAt: pos.timestamp.toUtc(), latitude: pos.latitude, longitude: pos.longitude,
          accuracy: pos.accuracy > 0 ? pos.accuracy : null, isMocked: pos.isMocked);
    } catch (_) {
      return null;
    }
  }

  @override
  Future<void> openSettings() async {
    // A browser has no app settings page: the site permission is changed from the address bar.
    if (kIsWeb) return;
    await Geolocator.openAppSettings();
  }
}
