import 'package:driver_app/core/layout.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('size classes: phone, tablet, computer', () {
    expect(CgLayout.widthOf(360), CgWidth.compact);
    expect(CgLayout.widthOf(599), CgWidth.compact);
    expect(CgLayout.widthOf(600), CgWidth.medium);
    expect(CgLayout.widthOf(1023), CgWidth.medium);
    expect(CgLayout.widthOf(1024), CgWidth.expanded);
  });

  Future<bool> twoColumns(WidgetTester tester, Size size) async {
    late bool result;
    await tester.pumpWidget(MediaQuery(
      data: MediaQueryData(size: size),
      child: Builder(builder: (c) {
        result = CgLayout.useTwoColumns(c);
        return const SizedBox();
      }),
    ));
    return result;
  }

  testWidgets('two columns on computers and phones held sideways only', (tester) async {
    expect(await twoColumns(tester, const Size(360, 800)), isFalse); // phone
    expect(await twoColumns(tester, const Size(820, 1180)), isFalse); // tablet upright
    expect(await twoColumns(tester, const Size(740, 360)), isTrue); // phone sideways
    expect(await twoColumns(tester, const Size(1180, 820)), isTrue); // tablet sideways
    expect(await twoColumns(tester, const Size(1440, 900)), isTrue); // computer
  });
}
