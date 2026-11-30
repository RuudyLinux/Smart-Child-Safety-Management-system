import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';

import 'rfid_reader.dart';

/// Collects the characters a keyboard-wedge reader types. A reader types a whole UID in a few milliseconds per
/// character; a pause longer than [maxGap] means a person typing (or an interrupted read), so the buffer restarts.
class WedgeBuffer {
  static const maxGap = Duration(milliseconds: 300);
  static const minLength = 4;
  static const maxLength = 100;

  final _text = StringBuffer();
  DateTime? _last;

  void add(String char, DateTime now) {
    if (_last != null && now.difference(_last!) > maxGap) _text.clear();
    _last = now;
    if (_text.length < maxLength) _text.write(char);
  }

  /// The UID collected so far, or null when there is no complete read. Empties the buffer.
  String? take(DateTime now) {
    final value = _text.toString().trim();
    _text.clear();
    _last = null;
    return value.length < minLength ? null : value;
  }
}

/// A USB RFID reader in keyboard (HID "wedge") mode, plugged into the phone with an OTG adapter. It types the card
/// number and usually Enter. The characters are passed on unchanged, so the same reader model used to register cards
/// at the school desk produces exactly the stored UID. Works with 125 kHz and 13.56 MHz readers alike.
class UsbWedgeRfidReader implements RfidReader {
  /// A reader that sends no Enter has finished after this pause.
  static const _idle = Duration(milliseconds: 500);

  Completer<RfidTag?>? _pending;
  WedgeBuffer _buffer = WedgeBuffer();
  Timer? _idleTimer;
  Timer? _timeoutTimer;

  @override
  RfidReaderKind get kind => RfidReaderKind.usb;

  @override
  String get displayName => 'USB reader';

  // A keyboard-wedge reader cannot be told apart from a keyboard, so it is always offered.
  @override
  Future<RfidAvailability> availability() async => RfidAvailability.ready;

  @override
  Future<RfidTag?> readOnce({Duration timeout = const Duration(seconds: 30)}) {
    _finish(null);
    final c = Completer<RfidTag?>();
    _pending = c;
    _buffer = WedgeBuffer();
    // Early handler: the reader's Enter must not also press whatever button has focus.
    FocusManager.instance.addEarlyKeyEventHandler(_onKey);
    _timeoutTimer = Timer(timeout, () => _finish(null));
    return c.future;
  }

  KeyEventResult _onKey(KeyEvent event) {
    final enter = event.logicalKey == LogicalKeyboardKey.enter || event.logicalKey == LogicalKeyboardKey.numpadEnter;
    final char = event.character;
    final printable = char != null && char.length == 1 && char.codeUnitAt(0) >= 0x20;
    if (event is! KeyDownEvent) return enter ? KeyEventResult.handled : KeyEventResult.ignored;
    if (enter) {
      _complete();
      return KeyEventResult.handled;
    }
    if (!printable) return KeyEventResult.ignored;
    _buffer.add(char, DateTime.now());
    _idleTimer?.cancel();
    _idleTimer = Timer(_idle, _complete);
    return KeyEventResult.handled;
  }

  void _complete() {
    _idleTimer?.cancel();
    final uid = _buffer.take(DateTime.now());
    if (uid != null) _finish(RfidTag(uid, kind));
  }

  void _finish(RfidTag? tag) {
    final p = _pending;
    _pending = null;
    _idleTimer?.cancel();
    _timeoutTimer?.cancel();
    if (p == null) return;
    FocusManager.instance.removeEarlyKeyEventHandler(_onKey);
    if (!p.isCompleted) p.complete(tag);
  }

  @override
  Future<void> cancel() async => _finish(null);
}
