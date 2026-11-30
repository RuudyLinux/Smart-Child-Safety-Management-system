import 'dart:async';

import 'package:flutter/foundation.dart';

import 'rfid_reader.dart';

/// DEVELOPMENT ONLY. Lets a developer type a card UID when no reader hardware is at hand. It is labelled on screen as a
/// development scan, and [RfidReaderFactory] never offers it in a release build. The server treats its UIDs exactly
/// like any other: a mock scan proves nothing about a physical card and is never presented as one.
class MockRfidReader implements RfidReader {
  MockRfidReader() : assert(!kReleaseMode, 'The development RFID reader must never run in a release build.');

  Completer<RfidTag?>? _pending;

  @override
  RfidReaderKind get kind => RfidReaderKind.developmentMock;

  @override
  String get displayName => 'Development reader (typed UID)';

  @override
  Future<RfidAvailability> availability() async => kReleaseMode ? RfidAvailability.unsupported : RfidAvailability.ready;

  @override
  Future<RfidTag?> readOnce({Duration timeout = const Duration(seconds: 30)}) {
    _pending?.complete(null);
    final c = Completer<RfidTag?>();
    _pending = c;
    return c.future;
  }

  /// Called by the development entry field.
  void present(String uid) {
    final p = _pending;
    if (p == null || p.isCompleted) return;
    _pending = null;
    final clean = uid.replaceAll(RegExp(r'[^A-Za-z0-9]'), '').toUpperCase();
    p.complete(clean.isEmpty ? null : RfidTag(clean, kind));
  }

  bool get isWaiting => _pending != null && !_pending!.isCompleted;

  @override
  Future<void> cancel() async {
    final p = _pending;
    _pending = null;
    if (p != null && !p.isCompleted) p.complete(null);
  }
}

/// Chooses the readers the app may use. In a release build only real hardware is offered.
class RfidReaderFactory {
  final List<RfidReader> readers;
  RfidReaderFactory(this.readers);

  /// The USB reader is first: it is what this school uses. Browsers have no NFC access for web apps here, so the web
  /// build offers the USB reader only.
  factory RfidReaderFactory.forPlatform({required RfidReader usb, required RfidReader nfc, bool web = kIsWeb}) =>
      RfidReaderFactory([usb, if (!web) nfc, if (!kReleaseMode) MockRfidReader()]);

  List<RfidReader> get available => readers.where((r) => !(kReleaseMode && r.kind == RfidReaderKind.developmentMock)).toList();
}
