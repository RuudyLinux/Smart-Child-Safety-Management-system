import 'dart:async';
import 'dart:typed_data';

import 'package:flutter/foundation.dart' show TargetPlatform, defaultTargetPlatform, kIsWeb;

import 'package:nfc_manager/nfc_manager.dart';
import 'package:nfc_manager/nfc_manager_android.dart';
import 'package:nfc_manager/nfc_manager_ios.dart';

import 'rfid_reader.dart';

/// The phone's built-in NFC reader. Works only with 13.56 MHz cards (ISO 14443 A/B, ISO 15693): MIFARE, NTAG,
/// DESFire. It cannot read 125 kHz proximity cards (EM4100, HID Prox); those need a Bluetooth or USB reader.
class NfcRfidReader implements RfidReader {
  Completer<RfidTag?>? _pending;

  @override
  RfidReaderKind get kind => RfidReaderKind.phoneNfc;

  @override
  String get displayName => 'Phone NFC (13.56 MHz)';

  @override
  Future<RfidAvailability> availability() async {
    if (kIsWeb) return RfidAvailability.unsupported;
    try {
      return switch (await NfcManager.instance.checkAvailability()) {
        NfcAvailability.enabled => RfidAvailability.ready,
        NfcAvailability.disabled => RfidAvailability.disabled,
        _ => RfidAvailability.unsupported,
      };
    } catch (_) {
      return RfidAvailability.unsupported;
    }
  }

  @override
  Future<RfidTag?> readOnce({Duration timeout = const Duration(seconds: 30)}) async {
    await cancel();
    final completer = Completer<RfidTag?>();
    _pending = completer;
    await NfcManager.instance.startSession(
      pollingOptions: {NfcPollingOption.iso14443, NfcPollingOption.iso15693},
      alertMessageIos: 'Hold the student card near the top of the phone.',
      onDiscovered: (tag) async {
        final id = _uidOf(tag);
        if (completer.isCompleted) return;
        if (id == null || id.isEmpty) {
          completer.completeError(RfidReadException('This card has no readable ID. Try again or use another card.'));
        } else {
          completer.complete(RfidTag(normaliseUid(id), kind));
        }
        await NfcManager.instance.stopSession(alertMessageIos: 'Card read');
      },
    );
    return completer.future.timeout(timeout, onTimeout: () async {
      await cancel();
      return null;
    });
  }

  static Uint8List? _uidOf(NfcTag tag) {
    try {
      if (kIsWeb) return null;
      if (defaultTargetPlatform == TargetPlatform.android) return NfcTagAndroid.from(tag)?.id;
      if (defaultTargetPlatform == TargetPlatform.iOS) return MiFareIos.from(tag)?.identifier ?? Iso7816Ios.from(tag)?.identifier;
    } catch (_) {}
    return null;
  }

  @override
  Future<void> cancel() async {
    final p = _pending;
    _pending = null;
    if (p != null && !p.isCompleted) p.complete(null);
    try {
      await NfcManager.instance.stopSession();
    } catch (_) {}
  }
}
