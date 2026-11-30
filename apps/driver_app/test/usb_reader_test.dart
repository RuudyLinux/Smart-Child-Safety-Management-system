import 'package:driver_app/rfid/rfid_reader.dart';
import 'package:driver_app/rfid/usb_wedge_rfid_reader.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('WedgeBuffer', () {
    final t0 = DateTime(2026);
    DateTime at(int ms) => t0.add(Duration(milliseconds: ms));

    String? type(WedgeBuffer b, String s, {int start = 0, int gap = 10}) {
      for (var i = 0; i < s.length; i++) {
        b.add(s[i], at(start + i * gap));
      }
      return b.take(at(start + s.length * gap));
    }

    test('returns the typed UID unchanged, as desk registration stores it', () {
      expect(type(WedgeBuffer(), '0004521987'), '0004521987');
      expect(type(WedgeBuffer(), '04a2:B3-c4'), '04a2:B3-c4');
    });

    test('slow typing by a person is discarded', () {
      expect(type(WedgeBuffer(), '12345678', gap: 400), isNull);
    });

    test('too short is ignored; a stale half-read does not prefix the next card', () {
      final b = WedgeBuffer();
      expect(type(b, '12'), isNull);
      b.add('9', at(1000));
      expect(type(b, '0004521987', start: 5000), '0004521987');
    });
  });

  group('UsbWedgeRfidReader', () {
    Future<void> keys(WidgetTester tester, String s) async {
      // Key events are delivered only once a widget tree exists, as in the running app.
      await tester.pumpWidget(const Focus(autofocus: true, child: SizedBox()));
      await tester.pump();
      for (final c in s.split('')) {
        await tester.sendKeyDownEvent(LogicalKeyboardKey.digit1, character: c);
        await tester.sendKeyUpEvent(LogicalKeyboardKey.digit1);
      }
    }

    testWidgets('Enter completes the read', (tester) async {
      final reader = UsbWedgeRfidReader();
      final pending = reader.readOnce();
      await keys(tester, '0004521987');
      await tester.sendKeyEvent(LogicalKeyboardKey.enter);
      final tag = await pending;
      expect(tag!.uid, '0004521987');
      expect(tag.source, RfidReaderKind.usb);
    });

    testWidgets('a reader that sends no Enter completes after a short pause', (tester) async {
      final reader = UsbWedgeRfidReader();
      final pending = reader.readOnce();
      await keys(tester, '0004521987');
      await tester.pump(const Duration(milliseconds: 600));
      expect((await pending)!.uid, '0004521987');
    });

    testWidgets('cancel returns null and later keys are ignored', (tester) async {
      final reader = UsbWedgeRfidReader();
      final pending = reader.readOnce();
      await reader.cancel();
      expect(await pending, isNull);
      await keys(tester, '0004521987');
      await tester.pump(const Duration(seconds: 1));
    });

    testWidgets('times out with null', (tester) async {
      final pending = UsbWedgeRfidReader().readOnce(timeout: const Duration(seconds: 5));
      await tester.pump(const Duration(seconds: 6));
      expect(await pending, isNull);
    });
  });
}
