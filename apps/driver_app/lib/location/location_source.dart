/// Where GPS fixes come from. The production source is the phone's GPS ([GeolocatorLocationSource]); tests use a fake.
/// There is deliberately no simulated source in the app: only real fixes are ever sent.
library;

class GpsFix {
  final DateTime recordedAt;
  final double latitude;
  final double longitude;
  final double? accuracy;
  final double? speed;
  final double? heading;

  /// Android reports fixes from mock-location apps. They are sent flagged and the server marks them Suspicious.
  final bool isMocked;

  GpsFix({
    required this.recordedAt,
    required this.latitude,
    required this.longitude,
    this.accuracy,
    this.speed,
    this.heading,
    this.isMocked = false,
  });

  Map<String, dynamic> toJson() => {
        'recordedAt': recordedAt.toUtc().toIso8601String(),
        'latitude': latitude,
        'longitude': longitude,
        'accuracy': accuracy,
        'speed': speed,
        'heading': heading,
        'isMocked': isMocked,
      };
}

enum LocationAccess {
  /// Allowed, including in the background.
  granted,

  /// Allowed only while the app is open: tracking stops when the phone is locked.
  foregroundOnly,
  denied,

  /// Denied and the phone will not ask again: the driver must allow it in the settings.
  deniedForever,

  /// Location services are switched off on the phone.
  serviceDisabled,
}

abstract class LocationSource {
  /// Checks and, if needed, asks for permission (ending with "always" where the platform allows).
  Future<LocationAccess> ensureAccess();

  /// Starts delivering fixes. Background delivery needs [LocationAccess.granted].
  Stream<GpsFix> start();

  Future<void> stop();

  /// One fresh fix now (for an emergency report), or null when permission or a fix is not available in time.
  Future<GpsFix?> currentFix();

  /// Opens the phone's settings for this app (for a permanently denied permission).
  Future<void> openSettings();
}
