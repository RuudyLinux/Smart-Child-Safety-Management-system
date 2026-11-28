/// RFID abstraction. Every reader, whatever its hardware, does one thing for the app: deliver the UID of the
/// student card that was just presented. The app sends that UID to the server, which alone decides whether the card
/// is valid, active, assigned and on this bus. A UID is an identifier, not proof: it can be copied, which is why a
/// home handover also needs the guardian's live face, and why cards with cryptographic authentication (MIFARE
/// DESFire EV2/EV3) are recommended — see docs/DRIVER_APP_RFID.md.
library;

/// How the reader is connected. Shown to the driver so a development reader is never mistaken for a real one.
enum RfidReaderKind {
  /// The phone's own NFC (13.56 MHz, ISO 14443 A/B, ISO 15693): MIFARE Classic/Ultralight/DESFire, NTAG.
  phoneNfc,

  /// A Bluetooth (BLE / SPP) reader. Integration point: implement [RfidReader] with the vendor SDK.
  bluetooth,

  /// A USB / OTG reader (keyboard-wedge or serial). Integration point.
  usb,

  /// DEVELOPMENT ONLY: UIDs typed in by hand. Never available in a release build.
  developmentMock,
}

class RfidTag {
  /// Upper-case hex UID without separators, e.g. "04A2B3C4D5E680".
  final String uid;
  final RfidReaderKind source;
  final DateTime readAt;

  RfidTag(this.uid, this.source, {DateTime? readAt}) : readAt = readAt ?? DateTime.now();

  bool get isDevelopmentScan => source == RfidReaderKind.developmentMock;
}

enum RfidAvailability { ready, disabled, unsupported }

abstract class RfidReader {
  RfidReaderKind get kind;
  String get displayName;

  Future<RfidAvailability> availability();

  /// Waits for one card and returns its UID, or null when cancelled. Throws [RfidReadException] on reader errors.
  Future<RfidTag?> readOnce({Duration timeout = const Duration(seconds: 30)});

  /// Stops a pending [readOnce].
  Future<void> cancel();
}

class RfidReadException implements Exception {
  final String message;
  RfidReadException(this.message);
  @override
  String toString() => message;
}

/// Normalises a UID the way the server stores them (hex, upper case, no separators).
String normaliseUid(List<int> bytes) => bytes.map((b) => b.toRadixString(16).padLeft(2, '0')).join().toUpperCase();
